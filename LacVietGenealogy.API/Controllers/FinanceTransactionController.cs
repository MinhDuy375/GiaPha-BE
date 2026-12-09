using LacVietGenealogy.API.Services;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>Phiếu thu / phiếu chi và chứng từ đính kèm (lưu riêng tư trong App_Data/finance).</summary>
[ApiController]
[Route("api/finance")]
[Authorize]
public sealed class FinanceTransactionController : ControllerBase
{
    private const long MaxFileSize = 10L * 1024 * 1024;
    private const int MaxAttachmentsPerTransaction = 20;
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".heic", ".pdf"
    };

    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTree;
    private readonly FinanceService _finance;
    private readonly IFileStorage _storage;

    public FinanceTransactionController(AppDbContext context, ICurrentFamilyTreeService familyTree, FinanceService finance, IFileStorage storage)
    {
        _context = context;
        _familyTree = familyTree;
        _finance = finance;
        _storage = storage;
    }

    private static string ViewPermission(FinancialTransactionType type) => type == FinancialTransactionType.Income ? "finance_income.view" : "finance_expense.view";
    private static string ManagePermission(FinancialTransactionType type) => type == FinancialTransactionType.Income ? "finance_income.manage" : "finance_expense.manage";
    private bool CanView(FinancialTransactionType type) =>
        FinanceAccess.HasAny(User, ViewPermission(type), ManagePermission(type), "finance_ledger.view")
        || (type == FinancialTransactionType.Expense && FinanceAccess.HasAny(User, "finance_expense.approve"));
    private bool CanManage(FinancialTransactionType type) => FinanceAccess.HasAny(User, ManagePermission(type));

    [HttpGet("transactions")]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] FinancialTransactionType type,
        [FromQuery] FinancialTransactionStatus? status,
        [FromQuery] Guid? fundId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? category,
        [FromQuery] Guid? memberId,
        [FromQuery] Guid? campaignId,
        CancellationToken ct)
    {
        if (!CanView(type)) return Forbid();
        var query = _context.FinancialTransactions.AsNoTracking().Where(item => item.Type == type);
        if (status != null) query = query.Where(item => item.Status == status);
        if (fundId != null) query = query.Where(item => item.FundId == fundId);
        if (from != null) query = query.Where(item => item.TransactionDate >= from.Value.Date);
        if (to != null) query = query.Where(item => item.TransactionDate <= to.Value.Date);
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(item => item.Category == category);
        if (memberId != null) query = query.Where(item => item.MemberId == memberId);
        if (campaignId != null) query = query.Where(item => item.CampaignId == campaignId);

        var lockDate = await _finance.GetLockDateAsync(ct);
        var rows = await Project(query.OrderByDescending(item => item.TransactionDate).ThenByDescending(item => item.CreatedAt)).ToListAsync(ct);
        return Ok(rows.Select(row => WithLock(row, lockDate)));
    }

    [HttpGet("transactions/{id:guid}")]
    public async Task<IActionResult> GetTransaction(Guid id, CancellationToken ct)
    {
        var row = await Project(_context.FinancialTransactions.AsNoTracking().Where(item => item.Id == id)).FirstOrDefaultAsync(ct);
        if (row == null) return NotFound();
        if (!CanView(row.Type)) return Forbid();
        var attachments = await _context.FinancialAttachments.AsNoTracking().Where(item => item.TransactionId == id)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new { item.Id, item.FileName, item.ContentType, item.FileSize, item.CreatedAt, item.CreatedByName })
            .ToListAsync(ct);
        var adjustments = await _context.FinancialTransactions.AsNoTracking().Where(item => item.AdjustsTransactionId == id)
            .Select(item => new { item.Id, item.Code, item.Type, item.Status, item.Amount, item.TransactionDate })
            .ToListAsync(ct);
        var lockDate = await _finance.GetLockDateAsync(ct);
        return Ok(new { transaction = WithLock(row, lockDate), attachments, adjustments });
    }

    [HttpPost("transactions")]
    public async Task<IActionResult> Create([FromBody] TransactionInput input, CancellationToken ct)
    {
        if (!CanManage(input.Type)) return Forbid();
        return await Run(async actor => (await _finance.CreateTransactionAsync(input, actor, ct)).Id, ct);
    }

    [HttpPut("transactions/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] TransactionInput input, CancellationToken ct)
    {
        var type = await TypeOf(id, ct);
        if (type == null) return NotFound();
        if (!CanManage(type.Value)) return Forbid();
        return await Run(async actor => (await _finance.UpdateTransactionAsync(id, input, actor, ct)).Id, ct);
    }

    [HttpPost("transactions/{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, CancellationToken ct)
    {
        var type = await TypeOf(id, ct);
        if (type == null) return NotFound();
        if (!CanManage(type.Value)) return Forbid();
        return await Run(async actor => (await _finance.SubmitAsync(id, actor, ct)).Id, ct);
    }

    [HttpPost("transactions/{id:guid}/approve")]
    [Authorize(Policy = "finance_expense.approve")]
    public async Task<IActionResult> Approve(Guid id, CancellationToken ct) =>
        await Run(async actor => (await _finance.ApproveAsync(id, actor, ct)).Id, ct);

    public sealed class ReasonInput
    {
        public string? Reason { get; set; }
    }

    [HttpPost("transactions/{id:guid}/reject")]
    [Authorize(Policy = "finance_expense.approve")]
    public async Task<IActionResult> Reject(Guid id, [FromBody] ReasonInput input, CancellationToken ct) =>
        await Run(async actor => (await _finance.RejectAsync(id, input.Reason, actor, ct)).Id, ct);

    [HttpPost("transactions/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, [FromBody] ReasonInput input, CancellationToken ct)
    {
        var type = await TypeOf(id, ct);
        if (type == null) return NotFound();
        if (!CanManage(type.Value)) return Forbid();
        return await Run(async actor => (await _finance.CancelAsync(id, input.Reason, actor, ct)).Id, ct);
    }

    [HttpDelete("transactions/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var type = await TypeOf(id, ct);
        if (type == null) return NotFound();
        if (!CanManage(type.Value)) return Forbid();
        try
        {
            var attachments = await _finance.DeleteDraftAsync(id, ct);
            foreach (var attachment in attachments) await DeleteFile(attachment, ct);
            return NoContent();
        }
        catch (FinanceException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // ── Chứng từ đính kèm ────────────────────────────────────────────────────
    [HttpPost("transactions/{id:guid}/attachments")]
    [RequestSizeLimit(MaxFileSize * 10 + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSize * 10 + 1024 * 1024)]
    public async Task<IActionResult> UploadAttachments(Guid id, [FromForm] List<IFormFile> files, CancellationToken ct)
    {
        var transaction = await _context.FinancialTransactions.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (transaction == null) return NotFound();
        if (!CanManage(transaction.Type)) return Forbid();
        if (transaction.Status == FinancialTransactionStatus.Cancelled) return BadRequest(new { message = "Phiếu đã hủy, không thêm chứng từ." });
        if (FinanceService.IsLocked(transaction.TransactionDate, await _finance.GetLockDateAsync(ct)))
            return BadRequest(new { message = "Phiếu thuộc kỳ đã khóa sổ." });
        files = files.Where(file => file.Length > 0).ToList();
        if (files.Count == 0) return BadRequest(new { message = "Vui lòng chọn file." });
        var existing = await _context.FinancialAttachments.CountAsync(item => item.TransactionId == id, ct);
        if (existing + files.Count > MaxAttachmentsPerTransaction)
            return BadRequest(new { message = $"Mỗi phiếu tối đa {MaxAttachmentsPerTransaction} chứng từ." });
        foreach (var file in files)
        {
            if (file.Length > MaxFileSize) return BadRequest(new { message = $"File \"{file.FileName}\" vượt quá 10MB." });
            if (!AllowedExtensions.Contains(Path.GetExtension(file.FileName))) return BadRequest(new { message = $"File \"{file.FileName}\" không đúng định dạng (chỉ nhận ảnh hoặc PDF)." });
        }

        var actor = await _finance.GetActorAsync(User, ct);
        foreach (var file in files)
        {
            var storedName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
            var contentType = new FileExtensionContentTypeProvider().TryGetContentType(file.FileName, out var type) ? type : "application/octet-stream";
            await using (var stream = file.OpenReadStream())
                await _storage.SaveAsync(AttachmentKey(transaction.FamilyTreeId, storedName), stream, contentType, ct);
            _context.FinancialAttachments.Add(new FinancialAttachment
            {
                FamilyTreeId = transaction.FamilyTreeId,
                TransactionId = transaction.Id,
                StoredFileName = storedName,
                FileName = Path.GetFileName(file.FileName),
                FileSize = file.Length,
                ContentType = contentType,
                CreatedByName = actor.Name
            });
        }
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("attachments/{id:guid}/file")]
    public async Task<IActionResult> GetAttachment(Guid id, [FromQuery] bool inline, CancellationToken ct)
    {
        var attachment = await _context.FinancialAttachments.AsNoTracking().Include(item => item.Transaction).FirstOrDefaultAsync(item => item.Id == id, ct);
        if (attachment == null) return NotFound();
        if (!CanView(attachment.Transaction.Type)) return Forbid();
        var stored = await _storage.OpenReadAsync(AttachmentKey(attachment.FamilyTreeId, attachment.StoredFileName), ct);
        if (stored == null) return NotFound(new { message = "Không tìm thấy file trên máy chủ." });
        return inline
            ? File(stored.Content, attachment.ContentType)
            : File(stored.Content, attachment.ContentType, attachment.FileName);
    }

    [HttpDelete("attachments/{id:guid}")]
    public async Task<IActionResult> DeleteAttachment(Guid id, CancellationToken ct)
    {
        var attachment = await _context.FinancialAttachments.Include(item => item.Transaction).FirstOrDefaultAsync(item => item.Id == id, ct);
        if (attachment == null) return NotFound();
        if (!CanManage(attachment.Transaction.Type)) return Forbid();
        if (FinanceService.IsLocked(attachment.Transaction.TransactionDate, await _finance.GetLockDateAsync(ct)))
            return BadRequest(new { message = "Phiếu thuộc kỳ đã khóa sổ." });
        await DeleteFile(attachment, ct);
        _context.FinancialAttachments.Remove(attachment);
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    // ── Tiện ích ─────────────────────────────────────────────────────────────
    private async Task<IActionResult> Run(Func<FinanceActor, Task<Guid>> action, CancellationToken ct)
    {
        try
        {
            var actor = await _finance.GetActorAsync(User, ct);
            var id = await action(actor);
            var result = await _context.FinancialTransactions.AsNoTracking().Where(item => item.Id == id)
                .Select(item => new { item.Id, item.Code, item.Status, item.FundId, FundBalance = item.Fund.CurrentBalance, FundName = item.Fund.Name })
                .FirstAsync(ct);
            return Ok(new
            {
                result.Id,
                result.Code,
                result.Status,
                result.FundId,
                result.FundName,
                result.FundBalance,
                warning = result.FundBalance < 0 ? $"Quỹ \"{result.FundName}\" đang âm {(-result.FundBalance):N0} đ." : null
            });
        }
        catch (FinanceException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "Có thao tác khác vừa cập nhật dữ liệu, vui lòng thử lại." });
        }
    }

    private async Task<FinancialTransactionType?> TypeOf(Guid id, CancellationToken ct) =>
        await _context.FinancialTransactions.Where(item => item.Id == id).Select(item => (FinancialTransactionType?)item.Type).FirstOrDefaultAsync(ct);

    public sealed class TransactionRow
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public FinancialTransactionType Type { get; set; }
        public FinancialTransactionStatus Status { get; set; }
        public Guid FundId { get; set; }
        public string FundName { get; set; } = string.Empty;
        public DateTime TransactionDate { get; set; }
        public string? LunarDate { get; set; }
        public string Category { get; set; } = string.Empty;
        public long Amount { get; set; }
        public PaymentMethod PaymentMethod { get; set; }
        public string? Description { get; set; }
        public Guid? MemberId { get; set; }
        public string? MemberName { get; set; }
        public string? CounterpartyName { get; set; }
        public string? CounterpartyAddress { get; set; }
        public Guid? FamilyEventId { get; set; }
        public string? FamilyEventTitle { get; set; }
        public Guid? AncestralHallId { get; set; }
        public string? AncestralHallName { get; set; }
        public Guid? DeceasedProfileId { get; set; }
        public string? DeceasedName { get; set; }
        public Guid? CampaignId { get; set; }
        public string? CampaignName { get; set; }
        public Guid? PledgeId { get; set; }
        public bool IsAdjustment { get; set; }
        public Guid? AdjustsTransactionId { get; set; }
        public string? AdjustsCode { get; set; }
        public string? RejectReason { get; set; }
        public string? CancelReason { get; set; }
        public DateTime CreatedAt { get; set; }
        public string? CreatedByName { get; set; }
        public Guid? CreatedByUserId { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public string? UpdatedByName { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedByName { get; set; }
        public DateTime? CancelledAt { get; set; }
        public string? CancelledByName { get; set; }
        public int AttachmentCount { get; set; }
        public bool IsLocked { get; set; }
    }

    private static TransactionRow WithLock(TransactionRow row, DateTime? lockDate)
    {
        row.IsLocked = FinanceService.IsLocked(row.TransactionDate, lockDate);
        return row;
    }

    private IQueryable<TransactionRow> Project(IQueryable<FinancialTransaction> query) =>
        query.Select(item => new TransactionRow
        {
            Id = item.Id,
            Code = item.Code,
            Type = item.Type,
            Status = item.Status,
            FundId = item.FundId,
            FundName = item.Fund.Name,
            TransactionDate = item.TransactionDate,
            LunarDate = item.LunarDate,
            Category = item.Category,
            Amount = item.Amount,
            PaymentMethod = item.PaymentMethod,
            Description = item.Description,
            MemberId = item.MemberId,
            MemberName = item.Member != null ? item.Member.FullName : null,
            CounterpartyName = item.CounterpartyName,
            CounterpartyAddress = item.CounterpartyAddress,
            FamilyEventId = item.FamilyEventId,
            FamilyEventTitle = item.FamilyEvent != null ? item.FamilyEvent.Title : null,
            AncestralHallId = item.AncestralHallId,
            AncestralHallName = item.AncestralHall != null ? item.AncestralHall.Name : null,
            DeceasedProfileId = item.DeceasedProfileId,
            DeceasedName = item.DeceasedProfile != null ? item.DeceasedProfile.Member.FullName : null,
            CampaignId = item.CampaignId,
            CampaignName = item.Campaign != null ? item.Campaign.Name : null,
            PledgeId = item.PledgeId,
            IsAdjustment = item.IsAdjustment,
            AdjustsTransactionId = item.AdjustsTransactionId,
            AdjustsCode = item.AdjustsTransaction != null ? item.AdjustsTransaction.Code : null,
            RejectReason = item.RejectReason,
            CancelReason = item.CancelReason,
            CreatedAt = item.CreatedAt,
            CreatedByName = item.CreatedByName,
            CreatedByUserId = item.CreatedByUserId,
            UpdatedAt = item.UpdatedAt,
            UpdatedByName = item.UpdatedByName,
            ApprovedAt = item.ApprovedAt,
            ApprovedByName = item.ApprovedByName,
            CancelledAt = item.CancelledAt,
            CancelledByName = item.CancelledByName,
            AttachmentCount = item.Attachments.Count
        });

    private static string AttachmentKey(Guid familyTreeId, string storedFileName) =>
        $"finance/{familyTreeId}/{storedFileName}";

    private Task DeleteFile(FinancialAttachment attachment, CancellationToken ct) =>
        _storage.DeleteAsync(AttachmentKey(attachment.FamilyTreeId, attachment.StoredFileName), ct);
}
