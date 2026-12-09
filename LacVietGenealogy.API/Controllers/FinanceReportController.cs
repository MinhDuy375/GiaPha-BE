using System.Text.Json;
using LacVietGenealogy.API.Services;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>Sổ quỹ, báo cáo tổng hợp, bảng vàng công đức, khóa sổ và dữ liệu tra cứu cho các form tài chính.</summary>
[ApiController]
[Route("api/finance")]
[Authorize]
public sealed class FinanceReportController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTree;
    private readonly FinanceService _finance;

    public FinanceReportController(AppDbContext context, ICurrentFamilyTreeService familyTree, FinanceService finance)
    {
        _context = context;
        _familyTree = familyTree;
        _finance = finance;
    }

    /// <summary>Dữ liệu chọn trong form: quỹ, danh mục, thành viên, sự kiện, nhà thờ họ, mộ phần, đợt thu, mốc khóa sổ.</summary>
    [HttpGet("lookups")]
    public async Task<IActionResult> GetLookups(CancellationToken ct)
    {
        if (!FinanceAccess.HasAnyFinance(User)) return Forbid();
        var familyTreeId = _familyTree.FamilyTreeId;
        var funds = await _context.Funds.AsNoTracking().OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
            .Select(item => new { item.Id, item.Name, item.IsActive, item.CurrentBalance, item.ApprovalThreshold }).ToListAsync(ct);
        var categories = await _context.MasterData.AsNoTracking()
            .Where(item => (item.DataKey == FinanceService.IncomeCategoryKey || item.DataKey == FinanceService.ExpenseCategoryKey) && item.DeletedAt == null)
            .OrderBy(item => item.Id)
            .Select(item => new { item.DataKey, Value = item.DataValue, item.Name }).ToListAsync(ct);
        var members = await _context.Members.AsNoTracking().OrderBy(item => item.GenerationLevel).ThenBy(item => item.FullName)
            .Select(item => new { item.Id, item.FullName, item.GenerationLevel, item.IsAlive, item.IsInLaw, item.Gender }).ToListAsync(ct);
        var events = await _context.FamilyEvents.AsNoTracking().OrderByDescending(item => item.EventDate)
            .Select(item => new { item.Id, item.Title, item.EventDate }).ToListAsync(ct);
        var halls = await _context.AncestralHalls.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new { item.Id, item.Name }).ToListAsync(ct);
        var graves = await _context.DeceasedProfiles.AsNoTracking()
            .Where(item => item.FamilyTreeId == familyTreeId && item.DeletedAt == null)
            .OrderBy(item => item.Member.FullName)
            .Select(item => new { item.Id, Name = item.Member.FullName, item.CemeteryName }).ToListAsync(ct);
        var campaigns = await _context.ContributionCampaigns.AsNoTracking().OrderByDescending(item => item.StartDate)
            .Select(item => new { item.Id, item.Name, item.Status, item.FundId }).ToListAsync(ct);
        var lockDate = await _finance.GetLockDateAsync(ct);
        return Ok(new
        {
            funds,
            incomeCategories = categories.Where(item => item.DataKey == FinanceService.IncomeCategoryKey).Select(item => new { item.Value, item.Name }),
            expenseCategories = categories.Where(item => item.DataKey == FinanceService.ExpenseCategoryKey).Select(item => new { item.Value, item.Name }),
            members,
            events,
            halls,
            graves,
            campaigns,
            lockDate
        });
    }

    // ── Sổ quỹ chi tiết ──────────────────────────────────────────────────────
    [HttpGet("ledger")]
    [Authorize(Policy = "finance_ledger.view")]
    public async Task<IActionResult> GetLedger(
        [FromQuery] Guid? fundId, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] FinancialTransactionType? type, [FromQuery] string? category, [FromQuery] Guid? memberId,
        CancellationToken ct)
    {
        var funds = await _context.Funds.AsNoTracking().Where(item => fundId == null || item.Id == fundId).ToListAsync(ct);
        if (fundId != null && funds.Count == 0) return NotFound();
        var fundIds = funds.Select(item => item.Id).ToList();

        var completed = _context.FinancialTransactions.AsNoTracking()
            .Where(item => item.Status == FinancialTransactionStatus.Completed && fundIds.Contains(item.FundId));

        // Tồn đầu kỳ = số dư đầu quỹ + phát sinh hoàn tất trước ngày bắt đầu lọc.
        long opening = funds.Sum(item => item.OpeningBalance);
        if (from != null)
        {
            var before = completed.Where(item => item.TransactionDate < from.Value.Date);
            opening += (await before.Where(item => item.Type == FinancialTransactionType.Income).SumAsync(item => (long?)item.Amount, ct) ?? 0)
                     - (await before.Where(item => item.Type == FinancialTransactionType.Expense).SumAsync(item => (long?)item.Amount, ct) ?? 0);
        }

        var inRange = completed;
        if (from != null) inRange = inRange.Where(item => item.TransactionDate >= from.Value.Date);
        if (to != null) inRange = inRange.Where(item => item.TransactionDate <= to.Value.Date);
        var rows = await inRange
            .OrderBy(item => item.TransactionDate).ThenBy(item => item.CreatedAt)
            .Select(item => new LedgerRow
            {
                Id = item.Id,
                Code = item.Code,
                Type = item.Type,
                TransactionDate = item.TransactionDate,
                LunarDate = item.LunarDate,
                FundId = item.FundId,
                FundName = item.Fund.Name,
                Category = item.Category,
                Description = item.Description,
                MemberId = item.MemberId,
                PartyName = item.Member != null ? item.Member.FullName : item.CounterpartyName,
                Amount = item.Amount,
                PaymentMethod = item.PaymentMethod,
                IsAdjustment = item.IsAdjustment
            })
            .ToListAsync(ct);

        // Tồn lũy kế luôn tính trên toàn bộ phát sinh của quỹ đã chọn; lọc loại / danh mục / thành viên chỉ ẩn bớt dòng.
        long running = opening, totalIncome = 0, totalExpense = 0;
        foreach (var row in rows)
        {
            if (row.Type == FinancialTransactionType.Income) { running += row.Amount; totalIncome += row.Amount; }
            else { running -= row.Amount; totalExpense += row.Amount; }
            row.RunningBalance = running;
        }
        var visible = rows
            .Where(row => type == null || row.Type == type)
            .Where(row => string.IsNullOrWhiteSpace(category) || row.Category == category)
            .Where(row => memberId == null || row.MemberId == memberId)
            .ToList();

        return Ok(new
        {
            openingBalance = opening,
            totalIncome,
            totalExpense,
            closingBalance = running,
            filteredIncome = visible.Where(row => row.Type == FinancialTransactionType.Income).Sum(row => row.Amount),
            filteredExpense = visible.Where(row => row.Type == FinancialTransactionType.Expense).Sum(row => row.Amount),
            rows = visible
        });
    }

    public sealed class LedgerRow
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public FinancialTransactionType Type { get; set; }
        public DateTime TransactionDate { get; set; }
        public string? LunarDate { get; set; }
        public Guid FundId { get; set; }
        public string FundName { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string? Description { get; set; }
        public Guid? MemberId { get; set; }
        public string? PartyName { get; set; }
        public long Amount { get; set; }
        public PaymentMethod PaymentMethod { get; set; }
        public bool IsAdjustment { get; set; }
        public long RunningBalance { get; set; }
    }

    // ── Báo cáo tổng hợp ─────────────────────────────────────────────────────
    [HttpGet("summary")]
    [Authorize(Policy = "finance_report.view")]
    public async Task<IActionResult> GetSummary([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct)
    {
        var funds = await _context.Funds.AsNoTracking().OrderBy(item => item.SortOrder).ThenBy(item => item.Name).ToListAsync(ct);
        var all = await _context.FinancialTransactions.AsNoTracking()
            .Where(item => item.Status == FinancialTransactionStatus.Completed && (to == null || item.TransactionDate <= to.Value.Date))
            .Select(item => new { item.FundId, item.Type, item.Category, item.Amount, item.TransactionDate })
            .ToListAsync(ct);
        var fromDate = from?.Date;
        var inRange = all.Where(item => fromDate == null || item.TransactionDate >= fromDate).ToList();
        long Signed(FinancialTransactionType type, long amount) => type == FinancialTransactionType.Income ? amount : -amount;

        var fundRows = funds.Select(fund =>
        {
            var before = all.Where(item => item.FundId == fund.Id && fromDate != null && item.TransactionDate < fromDate).Sum(item => Signed(item.Type, item.Amount));
            var income = inRange.Where(item => item.FundId == fund.Id && item.Type == FinancialTransactionType.Income).Sum(item => item.Amount);
            var expense = inRange.Where(item => item.FundId == fund.Id && item.Type == FinancialTransactionType.Expense).Sum(item => item.Amount);
            var opening = fund.OpeningBalance + before;
            return new { fundId = fund.Id, fundName = fund.Name, fund.IsActive, opening, income, expense, closing = opening + income - expense };
        }).ToList();

        var byQuarter = inRange
            .GroupBy(item => new { item.TransactionDate.Year, Quarter = (item.TransactionDate.Month - 1) / 3 + 1 })
            .OrderBy(group => group.Key.Year).ThenBy(group => group.Key.Quarter)
            .Select(group => new
            {
                group.Key.Year,
                group.Key.Quarter,
                income = group.Where(item => item.Type == FinancialTransactionType.Income).Sum(item => item.Amount),
                expense = group.Where(item => item.Type == FinancialTransactionType.Expense).Sum(item => item.Amount)
            }).ToList();

        object ByCategory(FinancialTransactionType type) => inRange.Where(item => item.Type == type)
            .GroupBy(item => item.Category)
            .Select(group => new { category = group.Key, amount = group.Sum(item => item.Amount), count = group.Count() })
            .OrderByDescending(item => item.amount).ToList();

        return Ok(new
        {
            funds = fundRows,
            totals = new
            {
                opening = fundRows.Sum(item => item.opening),
                income = fundRows.Sum(item => item.income),
                expense = fundRows.Sum(item => item.expense),
                closing = fundRows.Sum(item => item.closing)
            },
            byQuarter,
            incomeByCategory = ByCategory(FinancialTransactionType.Income),
            expenseByCategory = ByCategory(FinancialTransactionType.Expense),
            years = all.Select(item => item.TransactionDate.Year).Distinct().OrderByDescending(year => year).ToList()
        });
    }

    // ── Bảng vàng công đức ───────────────────────────────────────────────────
    [HttpGet("honor-board")]
    [Authorize(Policy = "finance_report.view")]
    public async Task<IActionResult> GetHonorBoard([FromQuery] int? year, [FromQuery] Guid? campaignId, [FromQuery] Guid? fundId, CancellationToken ct)
    {
        var query = _context.FinancialTransactions.AsNoTracking()
            .Where(item => item.Type == FinancialTransactionType.Income && item.Status == FinancialTransactionStatus.Completed && item.Category != "DIEU_CHINH");
        if (year != null) query = query.Where(item => item.TransactionDate.Year == year);
        if (campaignId != null) query = query.Where(item => item.CampaignId == campaignId);
        if (fundId != null) query = query.Where(item => item.FundId == fundId);
        var incomes = await query
            .Select(item => new { item.MemberId, item.CounterpartyName, item.CounterpartyAddress, item.Amount, item.TransactionDate })
            .ToListAsync(ct);

        var members = await _context.Members.AsNoTracking()
            .Select(item => new { item.Id, item.FullName, item.GenerationLevel, item.IsInLaw })
            .ToDictionaryAsync(item => item.Id, ct);
        var branchOf = await BuildBranchResolverAsync(ct);

        var donors = incomes
            .GroupBy(item => item.MemberId != null ? $"m:{item.MemberId}" : $"g:{(item.CounterpartyName ?? "Khách công đức").Trim().ToLowerInvariant()}")
            .Select(group =>
            {
                var first = group.First();
                var member = first.MemberId != null && members.TryGetValue(first.MemberId.Value, out var found) ? found : null;
                var branch = member != null ? branchOf(member.Id) : null;
                return new
                {
                    memberId = member?.Id,
                    name = member?.FullName ?? first.CounterpartyName ?? "Khách công đức",
                    address = member == null ? first.CounterpartyAddress : null,
                    generation = member?.GenerationLevel,
                    isGuest = member == null,
                    branchId = branch?.Id,
                    branchName = branch?.Name,
                    total = group.Sum(item => item.Amount),
                    count = group.Count(),
                    lastDate = group.Max(item => item.TransactionDate)
                };
            })
            .OrderByDescending(item => item.total).ThenBy(item => item.name)
            .ToList();

        var branches = donors
            .GroupBy(item => item.isGuest ? "guest" : item.branchId?.ToString() ?? "none")
            .Select(group => new
            {
                key = group.Key,
                name = group.Key == "guest" ? "Khách công đức" : group.First().branchName ?? "Chưa xác định chi",
                total = group.Sum(item => item.total),
                donorCount = group.Count()
            })
            .OrderByDescending(item => item.total)
            .ToList();

        return Ok(new { donors, branches, total = donors.Sum(item => item.total) });
    }

    private sealed record BranchInfo(Guid Id, string Name);

    /// <summary>
    /// Chi / nhánh của một thành viên = con của thủy tổ mà người đó là hậu duệ.
    /// Thủy tổ = thành viên không phải dâu/rể, không có cha mẹ, đời nhỏ nhất. Dâu/rể lấy theo chi của vợ/chồng.
    /// </summary>
    private async Task<Func<Guid, BranchInfo?>> BuildBranchResolverAsync(CancellationToken ct)
    {
        var members = await _context.Members.AsNoTracking()
            .Select(item => new { item.Id, item.FullName, item.GenerationLevel, item.IsInLaw }).ToListAsync(ct);
        var edges = await _context.ParentChildRelationships.AsNoTracking().Select(item => new { item.ParentId, item.ChildId }).ToListAsync(ct);
        var spouses = await _context.SpouseRelationships.AsNoTracking().Select(item => new { item.HusbandId, item.WifeId }).ToListAsync(ct);
        var parents = edges.GroupBy(item => item.ChildId).ToDictionary(group => group.Key, group => group.Select(item => item.ParentId).ToList());
        var byId = members.ToDictionary(item => item.Id);
        var roots = members.Where(item => !item.IsInLaw && !parents.ContainsKey(item.Id)).ToList();
        var minGeneration = roots.Count > 0 ? roots.Min(item => item.GenerationLevel) : 0;
        var founders = roots.Where(item => item.GenerationLevel == minGeneration).Select(item => item.Id).ToHashSet();
        var spouseOf = new Dictionary<Guid, Guid>();
        foreach (var pair in spouses)
        {
            spouseOf.TryAdd(pair.HusbandId, pair.WifeId);
            spouseOf.TryAdd(pair.WifeId, pair.HusbandId);
        }
        var cache = new Dictionary<Guid, BranchInfo?>();

        BranchInfo? Resolve(Guid memberId)
        {
            if (cache.TryGetValue(memberId, out var cached)) return cached;
            BranchInfo? result = null;
            if (byId.TryGetValue(memberId, out var member))
            {
                if (member.IsInLaw && !parents.ContainsKey(memberId))
                    result = spouseOf.TryGetValue(memberId, out var spouseId) && byId.TryGetValue(spouseId, out var spouse) && !spouse.IsInLaw ? Resolve(spouseId) : null;
                else if (founders.Contains(memberId))
                    result = new BranchInfo(memberId, $"Thủy tổ · {member.FullName}");
                else
                {
                    // Đi ngược lên theo cha mẹ (ưu tiên người không phải dâu/rể) tới khi gặp con của thủy tổ.
                    var current = memberId;
                    var visited = new HashSet<Guid>();
                    while (visited.Add(current) && parents.TryGetValue(current, out var parentIds))
                    {
                        var parentId = parentIds.FirstOrDefault(id => byId.TryGetValue(id, out var p) && !p.IsInLaw);
                        if (parentId == Guid.Empty) parentId = parentIds[0];
                        if (founders.Contains(parentId))
                        {
                            result = byId.TryGetValue(current, out var head) ? new BranchInfo(head.Id, $"Chi {head.FullName}") : null;
                            break;
                        }
                        current = parentId;
                    }
                }
            }
            cache[memberId] = result;
            return result;
        }

        return Resolve;
    }

    // ── Khóa sổ ──────────────────────────────────────────────────────────────
    [HttpGet("periods")]
    public async Task<IActionResult> GetPeriods(CancellationToken ct)
    {
        if (!FinanceAccess.HasAnyFinance(User)) return Forbid();
        var periods = await _context.FinancialPeriodCloses.AsNoTracking().OrderByDescending(item => item.CloseDate).ThenByDescending(item => item.ClosedAt).ToListAsync(ct);
        return Ok(new
        {
            lockDate = await _finance.GetLockDateAsync(ct),
            periods = periods.Select(item => new
            {
                item.Id,
                item.CloseDate,
                item.Note,
                item.ClosedAt,
                item.ClosedByName,
                item.IsReopened,
                item.ReopenedAt,
                item.ReopenedByName,
                item.ReopenReason,
                balances = JsonSerializer.Deserialize<JsonElement>(item.BalanceSnapshot)
            })
        });
    }

    public sealed class ClosePeriodInput
    {
        public DateTime CloseDate { get; set; }
        public string? Note { get; set; }
    }

    [HttpPost("periods")]
    [Authorize(Policy = "finance_period.close")]
    public async Task<IActionResult> ClosePeriod([FromBody] ClosePeriodInput input, CancellationToken ct)
    {
        try
        {
            var actor = await _finance.GetActorAsync(User, ct);
            var period = await _finance.ClosePeriodAsync(input.CloseDate, input.Note, actor, ct);
            return Ok(new { period.Id });
        }
        catch (FinanceException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    public sealed class ReopenInput
    {
        public string? Reason { get; set; }
    }

    [HttpPost("periods/{id:guid}/reopen")]
    [Authorize(Policy = "finance_period.reopen")]
    public async Task<IActionResult> ReopenPeriod(Guid id, [FromBody] ReopenInput input, CancellationToken ct)
    {
        try
        {
            var actor = await _finance.GetActorAsync(User, ct);
            await _finance.ReopenPeriodAsync(id, input.Reason, actor, ct);
            return NoContent();
        }
        catch (FinanceException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
