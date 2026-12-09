using System.Security.Claims;
using System.Text.Json;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Services;

/// <summary>Lỗi nghiệp vụ tài chính, controller trả về 400 kèm message.</summary>
public sealed class FinanceException(string message) : Exception(message);

/// <summary>Người đang thao tác (ghi vết kiểm toán + kiểm tra quyền).</summary>
public sealed record FinanceActor(Guid? UserId, string? Name, IReadOnlySet<string> Permissions)
{
    public bool Has(string permission) => Permissions.Contains(permission);
    public bool HasAny(params string[] permissions) => permissions.Any(Permissions.Contains);
}

public sealed class TransactionInput
{
    public FinancialTransactionType Type { get; set; }
    public Guid FundId { get; set; }
    public DateTime TransactionDate { get; set; }
    public string? LunarDate { get; set; }
    public string Category { get; set; } = string.Empty;
    public long Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public string? Description { get; set; }
    public Guid? MemberId { get; set; }
    public string? CounterpartyName { get; set; }
    public string? CounterpartyAddress { get; set; }
    public Guid? FamilyEventId { get; set; }
    public Guid? AncestralHallId { get; set; }
    public Guid? DeceasedProfileId { get; set; }
    public Guid? CampaignId { get; set; }
    public Guid? AdjustsTransactionId { get; set; }
    /// <summary>true = lưu nháp; false = ghi sổ (thu) / gửi (chi).</summary>
    public bool SaveAsDraft { get; set; }
}

public sealed class PaymentInput
{
    public long Amount { get; set; }
    public DateTime TransactionDate { get; set; }
    public string? LunarDate { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public string? Description { get; set; }
}

/// <summary>
/// Mọi thao tác làm thay đổi tiền (tạo / sửa / gửi / duyệt / hủy phiếu, ghi nhận đóng góp) đi qua service này,
/// chạy trong một database transaction, và sau mỗi thay đổi số dư quỹ + số đã nộp của đợt thu được tính lại
/// từ các phiếu hoàn tất để luôn khớp tuyệt đối.
/// </summary>
public sealed class FinanceService
{
    public const string IncomeCategoryKey = "FIN_IN";
    public const string ExpenseCategoryKey = "FIN_OUT";
    public const string CampaignIncomeCategory = "VAN_DONG";

    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTree;

    public FinanceService(AppDbContext context, ICurrentFamilyTreeService familyTree)
    {
        _context = context;
        _familyTree = familyTree;
    }

    // ── Người thao tác ──────────────────────────────────────────────────────
    public async Task<FinanceActor> GetActorAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        Guid? userId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
        string? name = null;
        if (userId != null)
            name = await _context.Users.Where(item => item.Id == userId).Select(item => item.FullName ?? item.Username).FirstOrDefaultAsync(ct);
        var permissions = user.FindAll("permissions").Select(claim => claim.Value).ToHashSet();
        return new FinanceActor(userId, name, permissions);
    }

    // ── Khóa sổ ──────────────────────────────────────────────────────────────
    /// <summary>Ngày khóa sổ hiện hành (mọi phiếu có ngày &lt;= ngày này bị khóa). Null = chưa khóa.</summary>
    public async Task<DateTime?> GetLockDateAsync(CancellationToken ct) =>
        await _context.FinancialPeriodCloses.Where(item => !item.IsReopened)
            .OrderByDescending(item => item.CloseDate)
            .Select(item => (DateTime?)item.CloseDate)
            .FirstOrDefaultAsync(ct);

    public static bool IsLocked(DateTime date, DateTime? lockDate) => lockDate != null && date.Date <= lockDate.Value.Date;

    private static void EnsureOpen(DateTime date, DateTime? lockDate, string what = "Phiếu")
    {
        if (IsLocked(date, lockDate))
            throw new FinanceException($"{what} thuộc kỳ đã khóa sổ (đến ngày {lockDate:dd/MM/yyyy}). Hãy lập phiếu điều chỉnh trong kỳ đang mở.");
    }

    // ── Phiếu thu / chi ──────────────────────────────────────────────────────
    public async Task<FinancialTransaction> CreateTransactionAsync(TransactionInput input, FinanceActor actor, CancellationToken ct)
    {
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var lockDate = await GetLockDateAsync(ct);
        EnsureOpen(input.TransactionDate, lockDate, "Ngày giao dịch");

        var fund = await RequireFundAsync(input.FundId, requireActive: true, ct);
        var transaction = new FinancialTransaction
        {
            FamilyTreeId = _familyTree.FamilyTreeId,
            Type = input.Type,
            Status = FinancialTransactionStatus.Draft,
            CreatedByUserId = actor.UserId,
            CreatedByName = actor.Name
        };
        await ApplyInputAsync(transaction, input, ct);
        transaction.Code = await NextCodeAsync(input.Type, input.TransactionDate.Year, ct);
        _context.FinancialTransactions.Add(transaction);

        if (!input.SaveAsDraft)
            Submit(transaction, fund, actor);

        await _context.SaveChangesAsync(ct);
        await RecalculateAsync([transaction.FundId], transaction.PledgeId, ct);
        await dbTx.CommitAsync(ct);
        return transaction;
    }

    public async Task<FinancialTransaction> UpdateTransactionAsync(Guid id, TransactionInput input, FinanceActor actor, CancellationToken ct)
    {
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var transaction = await RequireTransactionAsync(id, ct);
        if (transaction.Status == FinancialTransactionStatus.Cancelled)
            throw new FinanceException("Phiếu đã hủy, không thể sửa.");
        var lockDate = await GetLockDateAsync(ct);
        EnsureOpen(transaction.TransactionDate, lockDate);
        EnsureOpen(input.TransactionDate, lockDate, "Ngày giao dịch mới");

        var oldFundId = transaction.FundId;
        var oldAmount = transaction.Amount;
        input.Type = transaction.Type;
        if (transaction.PledgeId != null)
        {
            // Phiếu sinh từ đợt thu: giữ nguyên quỹ, đợt, người nộp để không lệch với danh sách nghĩa vụ.
            input.FundId = transaction.FundId;
            input.CampaignId = transaction.CampaignId;
            input.MemberId = transaction.MemberId;
        }
        var fund = await RequireFundAsync(input.FundId, requireActive: input.FundId != oldFundId, ct);
        await ApplyInputAsync(transaction, input, ct);
        transaction.UpdatedAt = DateTime.UtcNow;
        transaction.UpdatedByUserId = actor.UserId;
        transaction.UpdatedByName = actor.Name;

        // Tăng số tiền phiếu chi đã hoàn tất vượt hạn mức mà người sửa không có quyền duyệt → quay lại chờ duyệt.
        if (transaction.Type == FinancialTransactionType.Expense
            && transaction.Status == FinancialTransactionStatus.Completed
            && transaction.Amount > oldAmount
            && NeedsApproval(fund, transaction.Amount)
            && !actor.Has("finance_expense.approve"))
        {
            transaction.Status = FinancialTransactionStatus.Pending;
            transaction.ApprovedAt = null;
            transaction.ApprovedByUserId = null;
            transaction.ApprovedByName = null;
        }

        if (!input.SaveAsDraft && transaction.Status == FinancialTransactionStatus.Draft)
            Submit(transaction, fund, actor);

        await _context.SaveChangesAsync(ct);
        await RecalculateAsync([oldFundId, transaction.FundId], transaction.PledgeId, ct);
        await dbTx.CommitAsync(ct);
        return transaction;
    }

    public async Task<FinancialTransaction> SubmitAsync(Guid id, FinanceActor actor, CancellationToken ct)
    {
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var transaction = await RequireTransactionAsync(id, ct);
        if (transaction.Status != FinancialTransactionStatus.Draft)
            throw new FinanceException("Chỉ gửi được phiếu đang ở trạng thái nháp.");
        EnsureOpen(transaction.TransactionDate, await GetLockDateAsync(ct));
        var fund = await RequireFundAsync(transaction.FundId, requireActive: true, ct);
        Submit(transaction, fund, actor);
        Touch(transaction, actor);
        await _context.SaveChangesAsync(ct);
        await RecalculateAsync([transaction.FundId], transaction.PledgeId, ct);
        await dbTx.CommitAsync(ct);
        return transaction;
    }

    public async Task<FinancialTransaction> ApproveAsync(Guid id, FinanceActor actor, CancellationToken ct)
    {
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var transaction = await RequireTransactionAsync(id, ct);
        if (transaction.Status != FinancialTransactionStatus.Pending)
            throw new FinanceException("Phiếu không ở trạng thái chờ duyệt.");
        EnsureOpen(transaction.TransactionDate, await GetLockDateAsync(ct));
        transaction.Status = FinancialTransactionStatus.Completed;
        transaction.ApprovedAt = DateTime.UtcNow;
        transaction.ApprovedByUserId = actor.UserId;
        transaction.ApprovedByName = actor.Name;
        transaction.RejectReason = null;
        await _context.SaveChangesAsync(ct);
        await RecalculateAsync([transaction.FundId], transaction.PledgeId, ct);
        await dbTx.CommitAsync(ct);
        return transaction;
    }

    public async Task<FinancialTransaction> RejectAsync(Guid id, string? reason, FinanceActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new FinanceException("Vui lòng nhập lý do từ chối.");
        var transaction = await RequireTransactionAsync(id, ct);
        if (transaction.Status != FinancialTransactionStatus.Pending)
            throw new FinanceException("Phiếu không ở trạng thái chờ duyệt.");
        transaction.Status = FinancialTransactionStatus.Draft;
        transaction.RejectReason = Trim(reason, 1000);
        Touch(transaction, actor);
        await _context.SaveChangesAsync(ct);
        return transaction;
    }

    public async Task<FinancialTransaction> CancelAsync(Guid id, string? reason, FinanceActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new FinanceException("Vui lòng nhập lý do hủy phiếu.");
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var transaction = await RequireTransactionAsync(id, ct);
        if (transaction.Status is FinancialTransactionStatus.Cancelled or FinancialTransactionStatus.Draft)
            throw new FinanceException(transaction.Status == FinancialTransactionStatus.Draft ? "Phiếu nháp thì xóa, không cần hủy." : "Phiếu đã hủy.");
        EnsureOpen(transaction.TransactionDate, await GetLockDateAsync(ct));
        transaction.Status = FinancialTransactionStatus.Cancelled;
        transaction.CancelReason = Trim(reason, 1000);
        transaction.CancelledAt = DateTime.UtcNow;
        transaction.CancelledByUserId = actor.UserId;
        transaction.CancelledByName = actor.Name;
        await _context.SaveChangesAsync(ct);
        await RecalculateAsync([transaction.FundId], transaction.PledgeId, ct);
        await dbTx.CommitAsync(ct);
        return transaction;
    }

    /// <summary>Xóa phiếu nháp (chưa ảnh hưởng số dư). Trả về danh sách file đính kèm cần xóa khỏi đĩa.</summary>
    public async Task<List<FinancialAttachment>> DeleteDraftAsync(Guid id, CancellationToken ct)
    {
        var transaction = await _context.FinancialTransactions.Include(item => item.Attachments).FirstOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new FinanceException("Không tìm thấy phiếu.");
        if (transaction.Status != FinancialTransactionStatus.Draft)
            throw new FinanceException("Chỉ xóa được phiếu nháp. Phiếu đã ghi sổ hãy dùng chức năng hủy.");
        var attachments = transaction.Attachments.ToList();
        _context.FinancialTransactions.Remove(transaction);
        await _context.SaveChangesAsync(ct);
        return attachments;
    }

    private static bool NeedsApproval(Fund fund, long amount) => fund.ApprovalThreshold != null && amount > fund.ApprovalThreshold.Value;

    private static void Submit(FinancialTransaction transaction, Fund fund, FinanceActor actor)
    {
        transaction.RejectReason = null;
        if (transaction.Type == FinancialTransactionType.Expense && NeedsApproval(fund, transaction.Amount))
        {
            transaction.Status = FinancialTransactionStatus.Pending;
            return;
        }
        transaction.Status = FinancialTransactionStatus.Completed;
    }

    private static void Touch(FinancialTransaction transaction, FinanceActor actor)
    {
        transaction.UpdatedAt = DateTime.UtcNow;
        transaction.UpdatedByUserId = actor.UserId;
        transaction.UpdatedByName = actor.Name;
    }

    private async Task ApplyInputAsync(FinancialTransaction transaction, TransactionInput input, CancellationToken ct)
    {
        if (input.Type is not (FinancialTransactionType.Income or FinancialTransactionType.Expense))
            throw new FinanceException("Loại phiếu không hợp lệ.");
        if (input.Amount <= 0) throw new FinanceException("Số tiền phải lớn hơn 0.");
        if (input.Amount > 1_000_000_000_000) throw new FinanceException("Số tiền quá lớn.");
        if (input.TransactionDate == default) throw new FinanceException("Vui lòng chọn ngày giao dịch.");
        if (!Enum.IsDefined(input.PaymentMethod)) throw new FinanceException("Hình thức thanh toán không hợp lệ.");

        var categoryKey = input.Type == FinancialTransactionType.Income ? IncomeCategoryKey : ExpenseCategoryKey;
        var category = input.Category?.Trim() ?? string.Empty;
        if (!await _context.MasterData.AnyAsync(item => item.DataKey == categoryKey && item.DataValue == category && item.DeletedAt == null, ct))
            throw new FinanceException(input.Type == FinancialTransactionType.Income ? "Vui lòng chọn nguồn thu hợp lệ." : "Vui lòng chọn mục đích chi hợp lệ.");

        if (input.MemberId != null && !await _context.Members.AnyAsync(item => item.Id == input.MemberId, ct))
            throw new FinanceException("Không tìm thấy thành viên.");
        var counterparty = Trim(input.CounterpartyName, 255);
        if (input.Type == FinancialTransactionType.Income && input.MemberId == null && counterparty == null)
            throw new FinanceException("Vui lòng chọn thành viên hoặc nhập tên người nộp.");

        if (input.FamilyEventId != null && !await _context.FamilyEvents.AnyAsync(item => item.Id == input.FamilyEventId, ct))
            throw new FinanceException("Không tìm thấy sự kiện.");
        if (input.AncestralHallId != null && !await _context.AncestralHalls.AnyAsync(item => item.Id == input.AncestralHallId, ct))
            throw new FinanceException("Không tìm thấy nhà thờ họ.");
        if (input.DeceasedProfileId != null && !await _context.DeceasedProfiles.AnyAsync(item => item.Id == input.DeceasedProfileId && item.FamilyTreeId == _familyTree.FamilyTreeId && item.DeletedAt == null, ct))
            throw new FinanceException("Không tìm thấy hồ sơ mộ phần.");
        if (input.CampaignId != null && input.CampaignId != transaction.CampaignId && !await _context.ContributionCampaigns.AnyAsync(item => item.Id == input.CampaignId, ct))
            throw new FinanceException("Không tìm thấy đợt thu.");
        if (input.AdjustsTransactionId != null)
        {
            if (input.AdjustsTransactionId == transaction.Id) throw new FinanceException("Phiếu không thể tự điều chỉnh chính nó.");
            if (!await _context.FinancialTransactions.AnyAsync(item => item.Id == input.AdjustsTransactionId, ct))
                throw new FinanceException("Không tìm thấy phiếu gốc cần điều chỉnh.");
        }

        transaction.FundId = input.FundId;
        transaction.TransactionDate = input.TransactionDate.Date;
        transaction.LunarDate = Trim(input.LunarDate, 50);
        transaction.Category = category;
        transaction.Amount = input.Amount;
        transaction.PaymentMethod = input.PaymentMethod;
        transaction.Description = Trim(input.Description, 2000);
        transaction.MemberId = input.MemberId;
        transaction.CounterpartyName = counterparty;
        transaction.CounterpartyAddress = Trim(input.CounterpartyAddress, 500);
        transaction.FamilyEventId = input.FamilyEventId;
        transaction.AncestralHallId = input.AncestralHallId;
        transaction.DeceasedProfileId = input.DeceasedProfileId;
        transaction.CampaignId = input.CampaignId;
        transaction.AdjustsTransactionId = input.AdjustsTransactionId;
        transaction.IsAdjustment = input.AdjustsTransactionId != null;
    }

    // ── Đợt thu: ghi nhận nộp tiền ───────────────────────────────────────────
    public async Task<FinancialTransaction> RecordPaymentAsync(Guid campaignId, Guid pledgeId, PaymentInput input, FinanceActor actor, CancellationToken ct)
    {
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var pledge = await _context.ContributionPledges.Include(item => item.Campaign).Include(item => item.Member)
            .FirstOrDefaultAsync(item => item.Id == pledgeId && item.CampaignId == campaignId, ct)
            ?? throw new FinanceException("Không tìm thấy dòng đóng góp.");
        if (pledge.Campaign.Status == ContributionCampaignStatus.Closed)
            throw new FinanceException("Đợt thu đã kết thúc, không ghi nhận thêm.");
        if (input.Amount <= 0) throw new FinanceException("Số tiền phải lớn hơn 0.");
        var date = input.TransactionDate == default ? DateTime.Today : input.TransactionDate.Date;
        EnsureOpen(date, await GetLockDateAsync(ct), "Ngày nộp");
        var fund = await RequireFundAsync(pledge.Campaign.FundId, requireActive: true, ct);

        var transaction = new FinancialTransaction
        {
            FamilyTreeId = _familyTree.FamilyTreeId,
            Type = FinancialTransactionType.Income,
            Status = FinancialTransactionStatus.Completed,
            FundId = fund.Id,
            TransactionDate = date,
            LunarDate = Trim(input.LunarDate, 50),
            Category = CampaignIncomeCategory,
            Amount = input.Amount,
            PaymentMethod = Enum.IsDefined(input.PaymentMethod) ? input.PaymentMethod : PaymentMethod.Cash,
            Description = Trim(input.Description, 2000) ?? $"Đóng góp {pledge.Campaign.Name}",
            MemberId = pledge.MemberId,
            CampaignId = pledge.CampaignId,
            PledgeId = pledge.Id,
            CreatedByUserId = actor.UserId,
            CreatedByName = actor.Name
        };
        transaction.Code = await NextCodeAsync(FinancialTransactionType.Income, date.Year, ct);
        _context.FinancialTransactions.Add(transaction);
        pledge.UpdatedAt = DateTime.UtcNow;
        pledge.UpdatedByName = actor.Name;
        await _context.SaveChangesAsync(ct);
        await RecalculateAsync([fund.Id], pledge.Id, ct);
        await dbTx.CommitAsync(ct);
        return transaction;
    }

    // ── Tính lại số dư ───────────────────────────────────────────────────────
    private async Task RecalculateAsync(IEnumerable<Guid> fundIds, Guid? pledgeId, CancellationToken ct)
    {
        foreach (var fundId in fundIds.Distinct())
            await RecalculateFundAsync(fundId, ct);
        if (pledgeId != null)
            await RecalculatePledgeAsync(pledgeId.Value, ct);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<long> ComputeFundBalanceAsync(Guid fundId, long openingBalance, DateTime? upTo, CancellationToken ct)
    {
        var query = _context.FinancialTransactions.Where(item => item.FundId == fundId && item.Status == FinancialTransactionStatus.Completed);
        if (upTo != null) query = query.Where(item => item.TransactionDate <= upTo.Value.Date);
        var income = await query.Where(item => item.Type == FinancialTransactionType.Income).SumAsync(item => (long?)item.Amount, ct) ?? 0;
        var expense = await query.Where(item => item.Type == FinancialTransactionType.Expense).SumAsync(item => (long?)item.Amount, ct) ?? 0;
        return openingBalance + income - expense;
    }

    /// <summary>Tính lại số dư quỹ từ phiếu hoàn tất. Trả về (số đang lưu trước đó, số đúng).</summary>
    public async Task<(long Stored, long Actual)> RecalculateFundAsync(Guid fundId, CancellationToken ct)
    {
        var fund = await _context.Funds.FirstOrDefaultAsync(item => item.Id == fundId, ct);
        if (fund == null) return (0, 0);
        var stored = fund.CurrentBalance;
        fund.CurrentBalance = await ComputeFundBalanceAsync(fund.Id, fund.OpeningBalance, null, ct);
        return (stored, fund.CurrentBalance);
    }

    public async Task RecalculatePledgeAsync(Guid pledgeId, CancellationToken ct)
    {
        var pledge = await _context.ContributionPledges.FirstOrDefaultAsync(item => item.Id == pledgeId, ct);
        if (pledge == null) return;
        pledge.PaidAmount = await _context.FinancialTransactions
            .Where(item => item.PledgeId == pledgeId && item.Status == FinancialTransactionStatus.Completed && item.Type == FinancialTransactionType.Income)
            .SumAsync(item => (long?)item.Amount, ct) ?? 0;
        pledge.Status = ComputePledgeStatus(pledge);
    }

    public static ContributionPledgeStatus ComputePledgeStatus(ContributionPledge pledge)
    {
        if (pledge.Status == ContributionPledgeStatus.Exempt) return ContributionPledgeStatus.Exempt;
        if (pledge.PaidAmount <= 0) return ContributionPledgeStatus.Unpaid;
        if (pledge.ExpectedAmount <= 0 || pledge.PaidAmount >= pledge.ExpectedAmount) return ContributionPledgeStatus.Paid;
        return ContributionPledgeStatus.Partial;
    }

    // ── Khóa sổ ──────────────────────────────────────────────────────────────
    public async Task<FinancialPeriodClose> ClosePeriodAsync(DateTime closeDate, string? note, FinanceActor actor, CancellationToken ct)
    {
        closeDate = closeDate.Date;
        if (closeDate == default) throw new FinanceException("Vui lòng chọn ngày khóa sổ.");
        if (closeDate > DateTime.Today) throw new FinanceException("Không khóa sổ cho ngày trong tương lai.");
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var lockDate = await GetLockDateAsync(ct);
        if (lockDate != null && closeDate <= lockDate.Value)
            throw new FinanceException($"Ngày khóa sổ phải sau mốc đã khóa ({lockDate:dd/MM/yyyy}).");
        var unfinished = await _context.FinancialTransactions.CountAsync(item =>
            item.TransactionDate <= closeDate && (item.Status == FinancialTransactionStatus.Draft || item.Status == FinancialTransactionStatus.Pending), ct);
        if (unfinished > 0)
            throw new FinanceException($"Còn {unfinished} phiếu nháp / chờ duyệt trong kỳ. Hãy xử lý xong trước khi khóa sổ.");

        var funds = await _context.Funds.AsNoTracking().OrderBy(item => item.SortOrder).ThenBy(item => item.Name).ToListAsync(ct);
        var snapshot = new List<object>();
        foreach (var fund in funds)
            snapshot.Add(new { fundId = fund.Id, fundName = fund.Name, balance = await ComputeFundBalanceAsync(fund.Id, fund.OpeningBalance, closeDate, ct) });

        var period = new FinancialPeriodClose
        {
            FamilyTreeId = _familyTree.FamilyTreeId,
            CloseDate = closeDate,
            Note = Trim(note, 1000),
            BalanceSnapshot = JsonSerializer.Serialize(snapshot),
            ClosedByUserId = actor.UserId,
            ClosedByName = actor.Name
        };
        _context.FinancialPeriodCloses.Add(period);
        await _context.SaveChangesAsync(ct);
        await dbTx.CommitAsync(ct);
        return period;
    }

    public async Task<FinancialPeriodClose> ReopenPeriodAsync(Guid id, string? reason, FinanceActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new FinanceException("Vui lòng nhập lý do mở khóa sổ.");
        var latest = await _context.FinancialPeriodCloses.Where(item => !item.IsReopened).OrderByDescending(item => item.CloseDate).FirstOrDefaultAsync(ct);
        if (latest == null || latest.Id != id)
            throw new FinanceException("Chỉ mở khóa được lần khóa sổ gần nhất.");
        latest.IsReopened = true;
        latest.ReopenedAt = DateTime.UtcNow;
        latest.ReopenedByUserId = actor.UserId;
        latest.ReopenedByName = actor.Name;
        latest.ReopenReason = Trim(reason, 1000);
        await _context.SaveChangesAsync(ct);
        return latest;
    }

    // ── Tiện ích ─────────────────────────────────────────────────────────────
    private async Task<Fund> RequireFundAsync(Guid fundId, bool requireActive, CancellationToken ct)
    {
        var fund = await _context.Funds.FirstOrDefaultAsync(item => item.Id == fundId, ct)
            ?? throw new FinanceException("Vui lòng chọn quỹ.");
        if (requireActive && !fund.IsActive)
            throw new FinanceException($"Quỹ \"{fund.Name}\" đang tạm ngưng, không nhận phiếu mới.");
        return fund;
    }

    private async Task<FinancialTransaction> RequireTransactionAsync(Guid id, CancellationToken ct) =>
        await _context.FinancialTransactions.FirstOrDefaultAsync(item => item.Id == id, ct)
        ?? throw new FinanceException("Không tìm thấy phiếu.");

    /// <summary>Sinh mã phiếu kế tiếp. UPDATE ... +1 giữ khóa dòng tới khi transaction kết thúc nên không trùng mã.</summary>
    private async Task<string> NextCodeAsync(FinancialTransactionType type, int year, CancellationToken ct)
    {
        var prefix = type == FinancialTransactionType.Income ? "PT" : "PC";
        var familyTreeId = _familyTree.FamilyTreeId;
        var updated = await _context.FinancialCodeSequences
            .Where(item => item.FamilyTreeId == familyTreeId && item.Prefix == prefix && item.Year == year)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.LastNumber, item => item.LastNumber + 1), ct);
        int number;
        if (updated == 0)
        {
            number = 1;
            _context.FinancialCodeSequences.Add(new FinancialCodeSequence { FamilyTreeId = familyTreeId, Prefix = prefix, Year = year, LastNumber = 1 });
            await _context.SaveChangesAsync(ct);
        }
        else
        {
            number = await _context.FinancialCodeSequences.AsNoTracking()
                .Where(item => item.FamilyTreeId == familyTreeId && item.Prefix == prefix && item.Year == year)
                .Select(item => item.LastNumber).FirstAsync(ct);
        }
        return $"{prefix}-{year}-{number:D4}";
    }

    public static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
