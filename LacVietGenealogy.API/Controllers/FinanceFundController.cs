using LacVietGenealogy.API.Services;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>Quyền đọc dữ liệu tài chính dùng chung (danh sách quỹ, danh mục...) cho người có bất kỳ quyền tài chính nào.</summary>
internal static class FinanceAccess
{
    public static bool HasAny(System.Security.Claims.ClaimsPrincipal user, params string[] codes) =>
        user.FindAll("permissions").Any(claim => codes.Contains(claim.Value));

    public static bool HasAnyFinance(System.Security.Claims.ClaimsPrincipal user) =>
        user.FindAll("permissions").Any(claim => claim.Value.StartsWith("finance_", StringComparison.Ordinal));
}

[ApiController]
[Route("api/finance/funds")]
[Authorize]
public sealed class FinanceFundController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTree;
    private readonly FinanceService _finance;

    public FinanceFundController(AppDbContext context, ICurrentFamilyTreeService familyTree, FinanceService finance)
    {
        _context = context;
        _familyTree = familyTree;
        _finance = finance;
    }

    [HttpGet]
    public async Task<IActionResult> GetFunds(CancellationToken ct)
    {
        if (!FinanceAccess.HasAnyFinance(User)) return Forbid();
        var funds = await _context.Funds.AsNoTracking()
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.Description,
                item.OpeningBalance,
                item.CurrentBalance,
                item.ApprovalThreshold,
                item.IsActive,
                item.SortOrder,
                item.CreatedByName,
                item.CreatedAt,
                item.UpdatedByName,
                item.UpdatedAt,
                TransactionCount = _context.FinancialTransactions.Count(tx => tx.FundId == item.Id),
                PendingCount = _context.FinancialTransactions.Count(tx => tx.FundId == item.Id && tx.Status == FinancialTransactionStatus.Pending),
                TotalIncome = _context.FinancialTransactions.Where(tx => tx.FundId == item.Id && tx.Status == FinancialTransactionStatus.Completed && tx.Type == FinancialTransactionType.Income).Sum(tx => (long?)tx.Amount) ?? 0,
                TotalExpense = _context.FinancialTransactions.Where(tx => tx.FundId == item.Id && tx.Status == FinancialTransactionStatus.Completed && tx.Type == FinancialTransactionType.Expense).Sum(tx => (long?)tx.Amount) ?? 0
            })
            .ToListAsync(ct);
        return Ok(funds);
    }

    public sealed class FundInput
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public long OpeningBalance { get; set; }
        public long? ApprovalThreshold { get; set; }
        public bool IsActive { get; set; } = true;
        public int SortOrder { get; set; }
    }

    [HttpPost]
    [Authorize(Policy = "finance_fund.manage")]
    public async Task<IActionResult> Create([FromBody] FundInput input, CancellationToken ct)
    {
        var error = Validate(input);
        if (error != null) return BadRequest(new { message = error });
        if (await _context.Funds.AnyAsync(item => item.Name == input.Name.Trim(), ct))
            return BadRequest(new { message = "Đã có quỹ cùng tên." });
        var actor = await _finance.GetActorAsync(User, ct);
        var fund = new Fund
        {
            FamilyTreeId = _familyTree.FamilyTreeId,
            Name = input.Name.Trim(),
            Description = FinanceService.Trim(input.Description, 1000),
            OpeningBalance = input.OpeningBalance,
            CurrentBalance = input.OpeningBalance,
            ApprovalThreshold = input.ApprovalThreshold,
            IsActive = input.IsActive,
            SortOrder = input.SortOrder,
            CreatedByUserId = actor.UserId,
            CreatedByName = actor.Name
        };
        _context.Funds.Add(fund);
        await _context.SaveChangesAsync(ct);
        return Ok(new { fund.Id });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "finance_fund.manage")]
    public async Task<IActionResult> Update(Guid id, [FromBody] FundInput input, CancellationToken ct)
    {
        var error = Validate(input);
        if (error != null) return BadRequest(new { message = error });
        var fund = await _context.Funds.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (fund == null) return NotFound();
        if (await _context.Funds.AnyAsync(item => item.Id != id && item.Name == input.Name.Trim(), ct))
            return BadRequest(new { message = "Đã có quỹ cùng tên." });
        if (input.OpeningBalance != fund.OpeningBalance && await _context.FinancialTransactions.AnyAsync(item => item.FundId == id, ct))
            return BadRequest(new { message = "Quỹ đã có phiếu thu / chi nên không sửa được số dư đầu kỳ. Hãy lập phiếu điều chỉnh." });

        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var actor = await _finance.GetActorAsync(User, ct);
        fund.Name = input.Name.Trim();
        fund.Description = FinanceService.Trim(input.Description, 1000);
        fund.OpeningBalance = input.OpeningBalance;
        fund.ApprovalThreshold = input.ApprovalThreshold;
        fund.IsActive = input.IsActive;
        fund.SortOrder = input.SortOrder;
        fund.UpdatedAt = DateTime.UtcNow;
        fund.UpdatedByUserId = actor.UserId;
        fund.UpdatedByName = actor.Name;
        await _finance.RecalculateFundAsync(fund.Id, ct);
        await _context.SaveChangesAsync(ct);
        await dbTx.CommitAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "finance_fund.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var fund = await _context.Funds.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (fund == null) return NotFound();
        if (await _context.FinancialTransactions.AnyAsync(item => item.FundId == id, ct) || await _context.ContributionCampaigns.AnyAsync(item => item.FundId == id, ct))
            return BadRequest(new { message = "Quỹ đã có phiếu hoặc đợt thu, không thể xóa. Hãy chuyển sang Tạm ngưng." });
        _context.Funds.Remove(fund);
        await _context.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Đối soát: tính lại số dư từ phiếu hoàn tất, sửa nếu lệch.</summary>
    [HttpPost("{id:guid}/reconcile")]
    [Authorize(Policy = "finance_fund.manage")]
    public async Task<IActionResult> Reconcile(Guid id, CancellationToken ct)
    {
        if (!await _context.Funds.AnyAsync(item => item.Id == id, ct)) return NotFound();
        await using var dbTx = await _context.Database.BeginTransactionAsync(ct);
        var (stored, actual) = await _finance.RecalculateFundAsync(id, ct);
        await _context.SaveChangesAsync(ct);
        await dbTx.CommitAsync(ct);
        return Ok(new { stored, actual, matched = stored == actual });
    }

    private static string? Validate(FundInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name)) return "Tên quỹ không được để trống.";
        if (input.Name.Trim().Length > 255) return "Tên quỹ quá dài.";
        if (input.OpeningBalance < 0) return "Số dư đầu kỳ không được âm.";
        if (input.ApprovalThreshold is < 0) return "Hạn mức duyệt không được âm.";
        return null;
    }
}
