using LacVietGenealogy.API.Services;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>Đợt thu / vận động đóng góp và danh sách nghĩa vụ đóng góp.</summary>
[ApiController]
[Route("api/finance/campaigns")]
[Authorize]
public sealed class FinanceCampaignController : ControllerBase
{
    private const int AdultAge = 18;

    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTree;
    private readonly FinanceService _finance;

    public FinanceCampaignController(AppDbContext context, ICurrentFamilyTreeService familyTree, FinanceService finance)
    {
        _context = context;
        _familyTree = familyTree;
        _finance = finance;
    }

    [HttpGet]
    [Authorize(Policy = "finance_campaign.view")]
    public async Task<IActionResult> GetCampaigns(CancellationToken ct)
    {
        var campaigns = await _context.ContributionCampaigns.AsNoTracking()
            .OrderByDescending(item => item.StartDate).ThenByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.Description,
                item.FundId,
                FundName = item.Fund.Name,
                item.StartDate,
                item.EndDate,
                item.AmountPerUnit,
                item.TargetType,
                item.BranchRootMemberId,
                BranchRootName = item.BranchRootMember != null ? item.BranchRootMember.FullName : null,
                item.Status,
                item.CreatedByName,
                item.CreatedAt,
                PledgeCount = item.Pledges.Count,
                PaidCount = item.Pledges.Count(p => p.Status == ContributionPledgeStatus.Paid),
                PartialCount = item.Pledges.Count(p => p.Status == ContributionPledgeStatus.Partial),
                UnpaidCount = item.Pledges.Count(p => p.Status == ContributionPledgeStatus.Unpaid),
                ExemptCount = item.Pledges.Count(p => p.Status == ContributionPledgeStatus.Exempt),
                ExpectedTotal = item.Pledges.Where(p => p.Status != ContributionPledgeStatus.Exempt).Sum(p => (long?)p.ExpectedAmount) ?? 0,
                PledgePaidTotal = item.Pledges.Sum(p => (long?)p.PaidAmount) ?? 0,
                CollectedTotal = _context.FinancialTransactions
                    .Where(tx => tx.CampaignId == item.Id && tx.Type == FinancialTransactionType.Income && tx.Status == FinancialTransactionStatus.Completed)
                    .Sum(tx => (long?)tx.Amount) ?? 0
            })
            .ToListAsync(ct);
        return Ok(campaigns);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "finance_campaign.view")]
    public async Task<IActionResult> GetCampaign(Guid id, CancellationToken ct)
    {
        var campaign = await _context.ContributionCampaigns.AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.Description,
                item.FundId,
                FundName = item.Fund.Name,
                FundIsActive = item.Fund.IsActive,
                item.StartDate,
                item.EndDate,
                item.AmountPerUnit,
                item.TargetType,
                item.BranchRootMemberId,
                BranchRootName = item.BranchRootMember != null ? item.BranchRootMember.FullName : null,
                item.Status,
                item.CreatedByName,
                item.CreatedAt,
                item.UpdatedByName,
                item.UpdatedAt,
                CollectedTotal = _context.FinancialTransactions
                    .Where(tx => tx.CampaignId == item.Id && tx.Type == FinancialTransactionType.Income && tx.Status == FinancialTransactionStatus.Completed)
                    .Sum(tx => (long?)tx.Amount) ?? 0
            })
            .FirstOrDefaultAsync(ct);
        if (campaign == null) return NotFound();

        var pledges = await _context.ContributionPledges.AsNoTracking()
            .Where(item => item.CampaignId == id)
            .OrderBy(item => item.Member.GenerationLevel).ThenBy(item => item.Member.FullName)
            .Select(item => new
            {
                item.Id,
                item.MemberId,
                MemberName = item.Member.FullName,
                item.Member.GenerationLevel,
                item.Member.Gender,
                item.Member.IsAlive,
                item.ExpectedAmount,
                item.PaidAmount,
                item.Status,
                item.Note,
                item.UpdatedAt,
                item.UpdatedByName,
                PaymentCount = _context.FinancialTransactions.Count(tx => tx.PledgeId == item.Id && tx.Status == FinancialTransactionStatus.Completed),
                LastPaymentDate = _context.FinancialTransactions
                    .Where(tx => tx.PledgeId == item.Id && tx.Status == FinancialTransactionStatus.Completed)
                    .Max(tx => (DateTime?)tx.TransactionDate)
            })
            .ToListAsync(ct);

        // Khoản thu gắn với đợt nhưng không thuộc danh sách nghĩa vụ (khách công đức, đóng thêm...).
        var otherIncomes = await _context.FinancialTransactions.AsNoTracking()
            .Where(tx => tx.CampaignId == id && tx.PledgeId == null && tx.Type == FinancialTransactionType.Income && tx.Status == FinancialTransactionStatus.Completed)
            .OrderByDescending(tx => tx.TransactionDate)
            .Select(tx => new { tx.Id, tx.Code, tx.TransactionDate, tx.Amount, Name = tx.Member != null ? tx.Member.FullName : tx.CounterpartyName })
            .ToListAsync(ct);

        return Ok(new { campaign, pledges, otherIncomes });
    }

    public sealed class CampaignInput
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public Guid FundId { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public long? AmountPerUnit { get; set; }
        public ContributionTargetType TargetType { get; set; }
        public Guid? BranchRootMemberId { get; set; }
        /// <summary>Tạo xong thì sinh luôn danh sách nghĩa vụ.</summary>
        public bool GeneratePledges { get; set; } = true;
    }

    [HttpPost]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> Create([FromBody] CampaignInput input, CancellationToken ct)
    {
        var error = await ValidateAsync(input, null, ct);
        if (error != null) return BadRequest(new { message = error });
        var actor = await _finance.GetActorAsync(User, ct);
        var campaign = new ContributionCampaign
        {
            FamilyTreeId = _familyTree.FamilyTreeId,
            CreatedByUserId = actor.UserId,
            CreatedByName = actor.Name
        };
        Apply(campaign, input);
        _context.ContributionCampaigns.Add(campaign);
        await _context.SaveChangesAsync(ct);
        var added = input.GeneratePledges ? await GenerateAsync(campaign, ct) : 0;
        return Ok(new { campaign.Id, added });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> Update(Guid id, [FromBody] CampaignInput input, CancellationToken ct)
    {
        var campaign = await _context.ContributionCampaigns.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (campaign == null) return NotFound();
        var error = await ValidateAsync(input, campaign, ct);
        if (error != null) return BadRequest(new { message = error });
        if (input.FundId != campaign.FundId && await _context.FinancialTransactions.AnyAsync(tx => tx.CampaignId == id, ct))
            return BadRequest(new { message = "Đợt thu đã có phiếu thu, không đổi được quỹ thụ hưởng." });

        var actor = await _finance.GetActorAsync(User, ct);
        var oldAmount = campaign.AmountPerUnit ?? 0;
        Apply(campaign, input);
        campaign.UpdatedAt = DateTime.UtcNow;
        campaign.UpdatedByName = actor.Name;

        // Đổi định mức: cập nhật các dòng còn đang để đúng định mức cũ (dòng đã chỉnh tay giữ nguyên).
        var newAmount = campaign.AmountPerUnit ?? 0;
        if (newAmount != oldAmount)
        {
            var pledges = await _context.ContributionPledges.Where(item => item.CampaignId == id && item.ExpectedAmount == oldAmount).ToListAsync(ct);
            foreach (var pledge in pledges)
            {
                pledge.ExpectedAmount = newAmount;
                pledge.Status = FinanceService.ComputePledgeStatus(pledge);
            }
        }
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var campaign = await _context.ContributionCampaigns.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (campaign == null) return NotFound();
        if (await _context.FinancialTransactions.AnyAsync(tx => tx.CampaignId == id, ct))
            return BadRequest(new { message = "Đợt thu đã có phiếu thu, không thể xóa. Hãy kết thúc đợt." });
        _context.ContributionCampaigns.Remove(campaign);
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/close")]
    [Authorize(Policy = "finance_campaign.manage")]
    public Task<IActionResult> Close(Guid id, CancellationToken ct) => SetStatus(id, ContributionCampaignStatus.Closed, ct);

    [HttpPost("{id:guid}/reopen")]
    [Authorize(Policy = "finance_campaign.manage")]
    public Task<IActionResult> Reopen(Guid id, CancellationToken ct) => SetStatus(id, ContributionCampaignStatus.Open, ct);

    private async Task<IActionResult> SetStatus(Guid id, ContributionCampaignStatus status, CancellationToken ct)
    {
        var campaign = await _context.ContributionCampaigns.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (campaign == null) return NotFound();
        var actor = await _finance.GetActorAsync(User, ct);
        campaign.Status = status;
        campaign.UpdatedAt = DateTime.UtcNow;
        campaign.UpdatedByName = actor.Name;
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Sinh lại danh sách: chỉ thêm người còn thiếu, không đụng tới dòng đã có.</summary>
    [HttpPost("{id:guid}/generate")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> Generate(Guid id, CancellationToken ct)
    {
        var campaign = await _context.ContributionCampaigns.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (campaign == null) return NotFound();
        if (campaign.Status == ContributionCampaignStatus.Closed) return BadRequest(new { message = "Đợt thu đã kết thúc." });
        return Ok(new { added = await GenerateAsync(campaign, ct) });
    }

    /// <summary>Xem trước số người sẽ được sinh theo phạm vi (dùng trên form tạo đợt).</summary>
    [HttpGet("preview")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> Preview([FromQuery] ContributionTargetType targetType, [FromQuery] Guid? branchRootMemberId, [FromQuery] DateTime? startDate, CancellationToken ct)
    {
        var ids = await EligibleMemberIdsAsync(targetType, branchRootMemberId, startDate ?? DateTime.Today, ct);
        return Ok(new { count = ids.Count });
    }

    public sealed class AddPledgesInput
    {
        public List<Guid> MemberIds { get; set; } = [];
        public long? ExpectedAmount { get; set; }
    }

    [HttpPost("{id:guid}/pledges")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> AddPledges(Guid id, [FromBody] AddPledgesInput input, CancellationToken ct)
    {
        var campaign = await _context.ContributionCampaigns.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (campaign == null) return NotFound();
        if (input.ExpectedAmount is < 0) return BadRequest(new { message = "Số phải nộp không được âm." });
        var existing = await _context.ContributionPledges.Where(item => item.CampaignId == id).Select(item => item.MemberId).ToListAsync(ct);
        var memberIds = await _context.Members.Where(item => input.MemberIds.Contains(item.Id) && !existing.Contains(item.Id)).Select(item => item.Id).ToListAsync(ct);
        foreach (var memberId in memberIds)
            _context.ContributionPledges.Add(NewPledge(campaign, memberId, input.ExpectedAmount ?? campaign.AmountPerUnit ?? 0));
        await _context.SaveChangesAsync(ct);
        return Ok(new { added = memberIds.Count });
    }

    public sealed class PledgeInput
    {
        public long ExpectedAmount { get; set; }
        public bool IsExempt { get; set; }
        public string? Note { get; set; }
    }

    [HttpPut("{id:guid}/pledges/{pledgeId:guid}")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> UpdatePledge(Guid id, Guid pledgeId, [FromBody] PledgeInput input, CancellationToken ct)
    {
        var pledge = await _context.ContributionPledges.FirstOrDefaultAsync(item => item.Id == pledgeId && item.CampaignId == id, ct);
        if (pledge == null) return NotFound();
        if (input.ExpectedAmount < 0) return BadRequest(new { message = "Số phải nộp không được âm." });
        if (input.IsExempt && string.IsNullOrWhiteSpace(input.Note)) return BadRequest(new { message = "Vui lòng ghi lý do miễn giảm." });
        var actor = await _finance.GetActorAsync(User, ct);
        pledge.ExpectedAmount = input.ExpectedAmount;
        pledge.Note = FinanceService.Trim(input.Note, 1000);
        pledge.Status = input.IsExempt ? ContributionPledgeStatus.Exempt : ContributionPledgeStatus.Unpaid;
        pledge.Status = FinanceService.ComputePledgeStatus(pledge);
        pledge.UpdatedAt = DateTime.UtcNow;
        pledge.UpdatedByName = actor.Name;
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/pledges/{pledgeId:guid}")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> DeletePledge(Guid id, Guid pledgeId, CancellationToken ct)
    {
        var pledge = await _context.ContributionPledges.FirstOrDefaultAsync(item => item.Id == pledgeId && item.CampaignId == id, ct);
        if (pledge == null) return NotFound();
        if (await _context.FinancialTransactions.AnyAsync(tx => tx.PledgeId == pledgeId, ct))
            return BadRequest(new { message = "Thành viên đã có phiếu nộp tiền trong đợt này, không thể bỏ khỏi danh sách." });
        _context.ContributionPledges.Remove(pledge);
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/pledges/{pledgeId:guid}/payments")]
    [Authorize(Policy = "finance_campaign.view")]
    public async Task<IActionResult> GetPayments(Guid id, Guid pledgeId, CancellationToken ct)
    {
        var payments = await _context.FinancialTransactions.AsNoTracking()
            .Where(tx => tx.CampaignId == id && tx.PledgeId == pledgeId)
            .OrderByDescending(tx => tx.TransactionDate).ThenByDescending(tx => tx.CreatedAt)
            .Select(tx => new { tx.Id, tx.Code, tx.TransactionDate, tx.LunarDate, tx.Amount, tx.PaymentMethod, tx.Status, tx.Description, tx.CreatedByName, tx.CreatedAt, tx.CancelReason })
            .ToListAsync(ct);
        return Ok(payments);
    }

    [HttpPost("{id:guid}/pledges/{pledgeId:guid}/payments")]
    [Authorize(Policy = "finance_campaign.manage")]
    public async Task<IActionResult> RecordPayment(Guid id, Guid pledgeId, [FromBody] PaymentInput input, CancellationToken ct)
    {
        try
        {
            var actor = await _finance.GetActorAsync(User, ct);
            var transaction = await _finance.RecordPaymentAsync(id, pledgeId, input, actor, ct);
            return Ok(new { transaction.Id, transaction.Code });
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

    // ── Sinh danh sách nghĩa vụ ──────────────────────────────────────────────
    private async Task<int> GenerateAsync(ContributionCampaign campaign, CancellationToken ct)
    {
        var eligible = await EligibleMemberIdsAsync(campaign.TargetType, campaign.BranchRootMemberId, campaign.StartDate, ct);
        var existing = (await _context.ContributionPledges.Where(item => item.CampaignId == campaign.Id).Select(item => item.MemberId).ToListAsync(ct)).ToHashSet();
        var toAdd = eligible.Where(memberId => !existing.Contains(memberId)).ToList();
        foreach (var memberId in toAdd)
            _context.ContributionPledges.Add(NewPledge(campaign, memberId, campaign.AmountPerUnit ?? 0));
        await _context.SaveChangesAsync(ct);
        return toAdd.Count;
    }

    private ContributionPledge NewPledge(ContributionCampaign campaign, Guid memberId, long expected) => new()
    {
        FamilyTreeId = campaign.FamilyTreeId,
        CampaignId = campaign.Id,
        MemberId = memberId,
        ExpectedAmount = expected,
        Status = ContributionPledgeStatus.Unpaid
    };

    /// <summary>
    /// Suất đinh (Person): nam, còn sống, không phải dâu/rể, từ 18 tuổi (tính tới ngày bắt đầu đợt; không rõ năm sinh thì vẫn đưa vào để thủ quỹ rà lại).
    /// Theo hộ (Household): chủ hộ là nam, còn sống, không phải dâu/rể, đã có vợ hoặc từ 18 tuổi — mỗi hộ một dòng.
    /// Có chọn thành viên gốc thì chỉ lấy người đó và hậu duệ.
    /// </summary>
    private async Task<List<Guid>> EligibleMemberIdsAsync(ContributionTargetType targetType, Guid? branchRootMemberId, DateTime referenceDate, CancellationToken ct)
    {
        var members = await _context.Members.AsNoTracking()
            .Where(item => item.Gender == 0 && item.IsAlive && !item.IsInLaw)
            .Select(item => new { item.Id, item.BirthDateSolar, item.BirthLunarYear, item.GenerationLevel, item.FullName })
            .ToListAsync(ct);

        HashSet<Guid>? branch = null;
        if (branchRootMemberId != null)
        {
            var edges = await _context.ParentChildRelationships.AsNoTracking().Select(item => new { item.ParentId, item.ChildId }).ToListAsync(ct);
            var children = edges.GroupBy(item => item.ParentId).ToDictionary(group => group.Key, group => group.Select(item => item.ChildId).ToList());
            branch = [branchRootMemberId.Value];
            var queue = new Queue<Guid>([branchRootMemberId.Value]);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (!children.TryGetValue(current, out var list)) continue;
                foreach (var child in list.Where(branch.Add))
                    queue.Enqueue(child);
            }
        }

        HashSet<Guid> married = [];
        if (targetType == ContributionTargetType.Household)
            married = (await _context.SpouseRelationships.AsNoTracking().Select(item => item.HusbandId).Distinct().ToListAsync(ct)).ToHashSet();

        int? AgeOf(DateTime? birthDate, int? lunarYear)
        {
            if (birthDate != null)
            {
                var age = referenceDate.Year - birthDate.Value.Year;
                if (birthDate.Value.Date > referenceDate.Date.AddYears(-age)) age--;
                return age;
            }
            return lunarYear != null ? referenceDate.Year - lunarYear.Value : null;
        }

        return members
            .Where(item => branch == null || branch.Contains(item.Id))
            .Where(item =>
            {
                var age = AgeOf(item.BirthDateSolar, item.BirthLunarYear);
                var adult = age == null || age >= AdultAge;
                return targetType == ContributionTargetType.Household ? adult || married.Contains(item.Id) : adult;
            })
            .OrderBy(item => item.GenerationLevel).ThenBy(item => item.FullName)
            .Select(item => item.Id)
            .ToList();
    }

    private async Task<string?> ValidateAsync(CampaignInput input, ContributionCampaign? existing, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) return "Tên đợt thu không được để trống.";
        if (input.Name.Trim().Length > 255) return "Tên đợt thu quá dài.";
        if (input.StartDate == default) return "Vui lòng chọn ngày bắt đầu.";
        if (input.EndDate != null && input.EndDate.Value.Date < input.StartDate.Date) return "Ngày kết thúc phải sau ngày bắt đầu.";
        if (input.AmountPerUnit is < 0) return "Mức đóng không được âm.";
        if (!Enum.IsDefined(input.TargetType)) return "Đối tượng áp dụng không hợp lệ.";
        var fund = await _context.Funds.AsNoTracking().FirstOrDefaultAsync(item => item.Id == input.FundId, ct);
        if (fund == null) return "Vui lòng chọn quỹ thụ hưởng.";
        if (!fund.IsActive && (existing == null || existing.FundId != fund.Id)) return $"Quỹ \"{fund.Name}\" đang tạm ngưng.";
        if (input.BranchRootMemberId != null && !await _context.Members.AnyAsync(item => item.Id == input.BranchRootMemberId, ct))
            return "Không tìm thấy thành viên gốc của chi / nhánh.";
        return null;
    }

    private static void Apply(ContributionCampaign campaign, CampaignInput input)
    {
        campaign.Name = input.Name.Trim();
        campaign.Description = FinanceService.Trim(input.Description, 2000);
        campaign.FundId = input.FundId;
        campaign.StartDate = input.StartDate.Date;
        campaign.EndDate = input.EndDate?.Date;
        campaign.AmountPerUnit = input.AmountPerUnit is > 0 ? input.AmountPerUnit : null;
        campaign.TargetType = input.TargetType;
        campaign.BranchRootMemberId = input.BranchRootMemberId;
    }
}
