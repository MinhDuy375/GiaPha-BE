using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.API.Services;

namespace LacVietGenealogy.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class MemberController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ICurrentFamilyTreeService _familyTreeService;

        public MemberController(AppDbContext context, ICurrentFamilyTreeService familyTreeService)
        {
            _context = context;
            _familyTreeService = familyTreeService;
        }

        // GET /api/member - Lấy tất cả thành viên trong dòng họ
        [HttpGet]
        [Authorize(Policy = "member_list.view")]
        public async Task<IActionResult> GetMembers()
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;

            var members = await _context.Members
                .Where(m => m.FamilyTreeId == familyTreeId)
                .Select(m => new
                {
                    m.Id,
                    m.FullName,
                    m.TabooName,
                    m.CourtesyName,
                    m.OtherNames,
                    m.Gender,
                    m.GenerationLevel,
                    m.BirthOrder,
                    m.IsInLaw,
                    BirthYear = m.BirthDateSolar.HasValue ? (int?)m.BirthDateSolar.Value.Year : null,
                    m.BirthMonth,
                    m.BirthDay,
                    DeathYear = m.DeathDateSolar.HasValue ? (int?)m.DeathDateSolar.Value.Year : null,
                    m.DeathMonth,
                    m.DeathDay,
                    m.BirthDateLunar,
                    m.BirthLunarYear,
                    m.BirthLunarMonth,
                    m.BirthLunarDay,
                    m.DeathDateLunar,
                    m.DeathLunarYear,
                    m.DeathLunarMonth,
                    m.DeathLunarDay,
                    m.IsAlive,
                    m.AvatarUrl,
                    m.Biography,
                    m.Note,
                    m.PhoneNumber,
                    m.Occupation,
                    m.CurrentResidence
                })
                .ToListAsync();

            return Ok(members);
        }

        // GET /api/member/dashboard-summary - Số liệu tổng hợp cho trang chủ.
        // Mọi thành viên của dòng họ đều xem được trang chủ nên chỉ trả về số liệu tổng hợp
        // và các trường tối thiểu để tính sinh nhật / ngày giỗ sắp tới (không có SĐT, nơi ở, ghi chú...).
        [HttpGet("dashboard-summary")]
        public async Task<IActionResult> GetDashboardSummary()
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;

            var members = await _context.Members
                .Where(m => m.FamilyTreeId == familyTreeId)
                .Select(m => new
                {
                    m.Id,
                    m.FullName,
                    m.Gender,
                    m.GenerationLevel,
                    m.IsAlive,
                    m.AvatarUrl,
                    BirthYear = m.BirthDateSolar.HasValue ? (int?)m.BirthDateSolar.Value.Year : null,
                    BirthMonth = m.BirthDateSolar.HasValue ? (int?)m.BirthDateSolar.Value.Month : m.BirthMonth,
                    BirthDay = m.BirthDateSolar.HasValue ? (int?)m.BirthDateSolar.Value.Day : m.BirthDay,
                    DeathYear = m.DeathDateSolar.HasValue ? (int?)m.DeathDateSolar.Value.Year : m.DeathLunarYear,
                    DeathMonth = m.DeathDateSolar.HasValue ? (int?)m.DeathDateSolar.Value.Month : m.DeathMonth,
                    DeathDay = m.DeathDateSolar.HasValue ? (int?)m.DeathDateSolar.Value.Day : m.DeathDay,
                    m.DeathLunarMonth,
                    m.DeathLunarDay
                })
                .ToListAsync();

            var generations = members
                .Where(m => m.GenerationLevel > 0)
                .GroupBy(m => m.GenerationLevel)
                .OrderBy(g => g.Key)
                .Select(g => new { Level = g.Key, Count = g.Count() })
                .ToList();

            return Ok(new
            {
                Total = members.Count,
                Male = members.Count(m => m.Gender == 0),
                Female = members.Count(m => m.Gender == 1),
                Alive = members.Count(m => m.IsAlive),
                Deceased = members.Count(m => !m.IsAlive),
                GenerationCount = generations.Count,
                Generations = generations,
                Birthdays = members
                    .Where(m => m.IsAlive && m.BirthMonth.HasValue && m.BirthDay.HasValue)
                    .Select(m => new { m.Id, m.FullName, m.Gender, m.AvatarUrl, m.BirthYear, m.BirthMonth, m.BirthDay }),
                Memorials = members
                    .Where(m => !m.IsAlive && ((m.DeathLunarMonth.HasValue && m.DeathLunarDay.HasValue) || (m.DeathMonth.HasValue && m.DeathDay.HasValue)))
                    .Select(m => new { m.Id, m.FullName, m.Gender, m.AvatarUrl, m.DeathYear, m.DeathMonth, m.DeathDay, m.DeathLunarMonth, m.DeathLunarDay })
            });
        }

        // GET /api/member/tree-data - Trả về dữ liệu đầy đủ cho UI cây gia phả
        // GET /api/member/statistics - Dữ liệu tối thiểu cho màn Thống kê dòng họ (không gồm SĐT, nơi ở, ghi chú).
        [HttpGet("statistics")]
        [Authorize(Policy = "statistics.view")]
        public async Task<IActionResult> GetStatisticsData()
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;
            var treeName = await _context.FamilyTrees
                .Where(tree => tree.Id == familyTreeId)
                .Select(tree => tree.Name)
                .FirstOrDefaultAsync();

            var members = await _context.Members
                .Where(m => m.FamilyTreeId == familyTreeId)
                .Select(m => new
                {
                    m.Id,
                    m.FullName,
                    m.Gender,
                    m.GenerationLevel,
                    m.IsInLaw,
                    m.IsAlive,
                    m.IsInfoVerified,
                    m.CreatedAt,
                    BirthYear = m.BirthDateSolar.HasValue ? (int?)m.BirthDateSolar.Value.Year : m.BirthLunarYear,
                    m.BirthMonth,
                    m.BirthDay,
                    DeathYear = m.DeathDateSolar.HasValue ? (int?)m.DeathDateSolar.Value.Year : m.DeathLunarYear,
                    m.DeathMonth,
                    m.DeathDay,
                    m.DeathLunarMonth,
                    m.DeathLunarDay,
                    m.AvatarUrl
                })
                .ToListAsync();

            var parentChild = await _context.ParentChildRelationships
                .Where(r => r.FamilyTreeId == familyTreeId)
                .Select(r => new { r.ParentId, r.ChildId })
                .ToListAsync();

            var spouses = await _context.SpouseRelationships
                .Where(r => r.FamilyTreeId == familyTreeId)
                .Select(r => new { r.HusbandId, r.WifeId })
                .ToListAsync();

            return Ok(new { treeName, members, parentChild, spouses });
        }

        [HttpGet("tree-data")]
        [Authorize(Policy = "tree_view.view")]
        public async Task<IActionResult> GetTreeData()
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;

            var members = await _context.Members
                .Where(m => m.FamilyTreeId == familyTreeId)
                .Select(m => new
                {
                    id = m.Id.ToString(),
                    full_name = m.FullName,
                    taboo_name = m.TabooName,
                    courtesy_name = m.CourtesyName,
                    other_names = m.OtherNames,
                    gender = m.Gender == 0 ? "male" : m.Gender == 1 ? "female" : "other",
                    birth_year = m.BirthDateSolar.HasValue ? (int?)m.BirthDateSolar.Value.Year : null,
                    birth_month = m.BirthMonth,
                    birth_day = m.BirthDay,
                    death_year = m.DeathDateSolar.HasValue ? (int?)m.DeathDateSolar.Value.Year : null,
                    death_month = m.DeathMonth,
                    death_day = m.DeathDay,
                    birth_date_lunar = m.BirthDateLunar,
                    birth_lunar_year = m.BirthLunarYear,
                    birth_lunar_month = m.BirthLunarMonth,
                    birth_lunar_day = m.BirthLunarDay,
                    death_date_lunar = m.DeathDateLunar,
                    birth_order = m.BirthOrder,
                    is_in_law = m.IsInLaw,
                    m.IsAlive,
                    avatar_url = m.AvatarUrl,
                    generation = m.GenerationLevel,
                    note = m.Note,
                    phone_number = m.PhoneNumber,
                    occupation = m.Occupation,
                    current_residence = m.CurrentResidence
                })
                .ToListAsync();

            var parentChildRels = await _context.ParentChildRelationships
                .Where(r => r.FamilyTreeId == familyTreeId)
                .Select(r => new
                {
                    id = r.Id.ToString(),
                    person_a = r.ParentId.ToString(),
                    person_b = r.ChildId.ToString(),
                    type = r.RelationshipType == 1 ? "adopted_child" : "biological_child",
                    order = r.ChildOrder
                })
                .ToListAsync();

            var spouseRels = await _context.SpouseRelationships
                .Where(r => r.FamilyTreeId == familyTreeId)
                .Select(r => new
                {
                    id = r.Id.ToString(),
                    person_a = r.HusbandId.ToString(),
                    person_b = r.WifeId.ToString(),
                    type = "marriage",
                    order = r.MarriageOrder
                })
                .ToListAsync();

            var relationships = parentChildRels.Cast<object>().Concat(spouseRels).ToList();

            return Ok(new { members, relationships });
        }

        [HttpGet("builder-data")]
        [Authorize(Policy = "member_list.view")]
        public async Task<IActionResult> GetBuilderData()
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;

            var members = await _context.Members
                .Where(member => member.FamilyTreeId == familyTreeId)
                .Select(member => new
                {
                    member.Id,
                    member.FullName,
                    member.TabooName,
                    member.CourtesyName,
                    member.OtherNames,
                    member.Gender,
                    member.GenerationLevel,
                    member.BirthOrder,
                    member.IsInLaw,
                    BirthYear = member.BirthDateSolar.HasValue ? (int?)member.BirthDateSolar.Value.Year : null,
                    member.BirthMonth,
                    member.BirthDay,
                    DeathYear = member.DeathDateSolar.HasValue ? (int?)member.DeathDateSolar.Value.Year : null,
                    member.DeathMonth,
                    member.DeathDay,
                    member.BirthDateLunar,
                    member.BirthLunarYear,
                    member.BirthLunarMonth,
                    member.BirthLunarDay,
                    member.DeathDateLunar,
                    member.DeathLunarYear,
                    member.DeathLunarMonth,
                    member.DeathLunarDay,
                    member.IsAlive,
                    member.AvatarUrl,
                    member.Biography,
                    member.Note,
                    member.PhoneNumber,
                    member.Occupation,
                    member.CurrentResidence
                })
                .ToListAsync();

            var parentChildRelationships = await _context.ParentChildRelationships
                .Where(relation => relation.FamilyTreeId == familyTreeId)
                .Select(relation => new
                {
                    id = relation.Id,
                    type = relation.RelationshipType == 1 ? "adopted_child" : "biological_child",
                    parentId = relation.ParentId,
                    childId = relation.ChildId,
                    order = relation.ChildOrder
                })
                .ToListAsync();

            var spouseRelationships = await _context.SpouseRelationships
                .Where(relation => relation.FamilyTreeId == familyTreeId)
                .Select(relation => new
                {
                    id = relation.Id,
                    type = "spouse",
                    personAId = relation.HusbandId,
                    personBId = relation.WifeId,
                    order = relation.MarriageOrder
                })
                .ToListAsync();

            return Ok(new
            {
                members,
                relationships = parentChildRelationships
                    .Cast<object>()
                    .Concat(spouseRelationships)
            });
        }

        /// <summary>
        /// Danh sách phân trang cho trang xây dựng phả hệ: sắp theo đời, thứ tự sinh, tên.
        /// Mỗi dòng kèm danh sách con để xổ xuống không cần gọi thêm. Có focusId thì trả đúng trang chứa người đó.
        /// </summary>
        [HttpGet("builder-list")]
        [Authorize(Policy = "member_list.view")]
        public async Task<IActionResult> GetBuilderList(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null,
            [FromQuery] int? gender = null,
            [FromQuery] string? status = null,
            [FromQuery] Guid? focusId = null)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;
            pageSize = Math.Clamp(pageSize, 5, 100);
            page = Math.Max(1, page);

            var totalAll = await _context.Members.CountAsync(m => m.FamilyTreeId == familyTreeId);

            var query = _context.Members.Where(m => m.FamilyTreeId == familyTreeId);
            var term = search?.Trim();
            if (!string.IsNullOrEmpty(term))
            {
                query = query.Where(m => m.FullName.Contains(term)
                    || (m.TabooName != null && m.TabooName.Contains(term))
                    || (m.CourtesyName != null && m.CourtesyName.Contains(term))
                    || (m.OtherNames != null && m.OtherNames.Contains(term)));
            }
            if (gender.HasValue) query = query.Where(m => m.Gender == gender.Value);
            if (status == "alive") query = query.Where(m => m.IsAlive);
            else if (status == "deceased") query = query.Where(m => !m.IsAlive);

            var ordered = query
                .OrderBy(m => m.GenerationLevel)
                .ThenBy(m => m.BirthOrder == null)
                .ThenBy(m => m.BirthOrder)
                .ThenBy(m => m.FullName)
                .ThenBy(m => m.Id);

            var total = await query.CountAsync();

            // Người mặc định khi chưa chọn ai: người đầu tiên của đời đầu (theo toàn bộ phả hệ).
            var defaultFocusId = await _context.Members
                .Where(m => m.FamilyTreeId == familyTreeId)
                .OrderBy(m => m.GenerationLevel)
                .ThenBy(m => m.BirthOrder == null)
                .ThenBy(m => m.BirthOrder)
                .ThenBy(m => m.FullName)
                .Select(m => (Guid?)m.Id)
                .FirstOrDefaultAsync();

            var focusFound = false;
            if (focusId.HasValue)
            {
                // Chỉ lấy Id đã sắp thứ tự để tìm vị trí, không tải cả hồ sơ.
                var ids = await ordered.Select(m => m.Id).ToListAsync();
                var index = ids.IndexOf(focusId.Value);
                if (index >= 0)
                {
                    page = index / pageSize + 1;
                    focusFound = true;
                }
            }

            var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            page = Math.Min(page, totalPages);

            var items = await ordered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(m => new
                {
                    m.Id,
                    m.FullName,
                    m.Gender,
                    m.GenerationLevel,
                    m.BirthOrder,
                    m.IsAlive
                })
                .ToListAsync();

            var itemIds = items.Select(i => i.Id).ToList();
            var childRows = await _context.ParentChildRelationships
                .Where(r => r.FamilyTreeId == familyTreeId && itemIds.Contains(r.ParentId))
                .Join(_context.Members, r => r.ChildId, c => c.Id, (r, c) => new
                {
                    r.ParentId,
                    relationId = r.Id,
                    c.Id,
                    c.FullName,
                    c.Gender,
                    c.GenerationLevel,
                    c.BirthOrder,
                    c.IsAlive
                })
                .ToListAsync();

            var childrenByParent = childRows
                .GroupBy(r => r.ParentId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderBy(c => c.BirthOrder == null).ThenBy(c => c.BirthOrder).ThenBy(c => c.FullName)
                        .Select(c => new { c.relationId, c.Id, c.FullName, c.Gender, c.GenerationLevel, c.IsAlive })
                        .ToList());

            return Ok(new
            {
                items = items.Select(i => new
                {
                    i.Id,
                    i.FullName,
                    i.Gender,
                    i.GenerationLevel,
                    i.BirthOrder,
                    i.IsAlive,
                    children = childrenByParent.TryGetValue(i.Id, out var kids) ? (object)kids : Array.Empty<object>()
                }),
                total,
                totalAll,
                page,
                pageSize,
                focusFound,
                defaultFocusId
            });
        }

        /// <summary>
        /// Hồ sơ đầy đủ của một thành viên cùng cha mẹ, vợ/chồng, con cái và các quan hệ trực tiếp của người đó.
        /// </summary>
        [HttpGet("builder-focus/{id:guid}")]
        [Authorize(Policy = "member_list.view")]
        public async Task<IActionResult> GetBuilderFocus(Guid id)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;

            var parentChild = await _context.ParentChildRelationships
                .Where(r => r.FamilyTreeId == familyTreeId && (r.ParentId == id || r.ChildId == id))
                .Select(r => new
                {
                    id = r.Id,
                    type = r.RelationshipType == 1 ? "adopted_child" : "biological_child",
                    parentId = r.ParentId,
                    childId = r.ChildId,
                    order = r.ChildOrder
                })
                .ToListAsync();

            var spouses = await _context.SpouseRelationships
                .Where(r => r.FamilyTreeId == familyTreeId && (r.HusbandId == id || r.WifeId == id))
                .Select(r => new
                {
                    id = r.Id,
                    type = "spouse",
                    personAId = r.HusbandId,
                    personBId = r.WifeId,
                    order = r.MarriageOrder
                })
                .ToListAsync();

            var memberIds = new HashSet<Guid> { id };
            foreach (var r in parentChild) { memberIds.Add(r.parentId); memberIds.Add(r.childId); }
            foreach (var r in spouses) { memberIds.Add(r.personAId); memberIds.Add(r.personBId); }

            var members = await _context.Members
                .Where(m => m.FamilyTreeId == familyTreeId && memberIds.Contains(m.Id))
                .Select(member => new
                {
                    member.Id,
                    member.FullName,
                    member.TabooName,
                    member.CourtesyName,
                    member.OtherNames,
                    member.Gender,
                    member.GenerationLevel,
                    member.BirthOrder,
                    member.IsInLaw,
                    BirthYear = member.BirthDateSolar.HasValue ? (int?)member.BirthDateSolar.Value.Year : null,
                    member.BirthMonth,
                    member.BirthDay,
                    DeathYear = member.DeathDateSolar.HasValue ? (int?)member.DeathDateSolar.Value.Year : null,
                    member.DeathMonth,
                    member.DeathDay,
                    member.BirthDateLunar,
                    member.BirthLunarYear,
                    member.BirthLunarMonth,
                    member.BirthLunarDay,
                    member.DeathDateLunar,
                    member.DeathLunarYear,
                    member.DeathLunarMonth,
                    member.DeathLunarDay,
                    member.IsAlive,
                    member.AvatarUrl,
                    member.Biography,
                    member.Note,
                    member.PhoneNumber,
                    member.Occupation,
                    member.CurrentResidence
                })
                .ToListAsync();

            if (!members.Any(m => m.Id == id)) return NotFound(new { message = "Không tìm thấy thành viên." });

            return Ok(new
            {
                members,
                relationships = parentChild.Cast<object>().Concat(spouses)
            });
        }

        public class CreateMemberRequest
        {
            public string FullName { get; set; } = string.Empty;
            public string? TabooName { get; set; }
            public string? CourtesyName { get; set; }
            public string? OtherNames { get; set; }
            public int Gender { get; set; } = 0; // 0: male, 1: female, 2: other
            public int? BirthYear { get; set; }
            public int? BirthMonth { get; set; }
            public int? BirthDay { get; set; }
            public int? DeathYear { get; set; }
            public int? DeathMonth { get; set; }
            public int? DeathDay { get; set; }
            public string? BirthDateLunar { get; set; }
            public int? BirthLunarYear { get; set; }
            public int? BirthLunarMonth { get; set; }
            public int? BirthLunarDay { get; set; }
            public string? DeathDateLunar { get; set; }
            public int? DeathLunarYear { get; set; }
            public int? DeathLunarMonth { get; set; }
            public int? DeathLunarDay { get; set; }
            public bool IsAlive { get; set; } = true;
            public int? BirthOrder { get; set; }
            public bool IsInLaw { get; set; }
            public bool IsInfoVerified { get; set; }
            public string? Biography { get; set; }
            public string? Note { get; set; }
            public string? PhoneNumber { get; set; }
            public string? Occupation { get; set; }
            public string? CurrentResidence { get; set; }
            public string? AvatarUrl { get; set; }
            public int GenerationLevel { get; set; } = 1;
            // Quan hệ cha-mẹ
            public Guid? FatherId { get; set; }
            public Guid? MotherId { get; set; }
            // Quan hệ vợ chồng  
            public Guid? SpouseId { get; set; }
        }

        [HttpPost]
        [Authorize(Policy = "member_list.create")]
        public async Task<IActionResult> CreateMember([FromBody] CreateMemberRequest request)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;

            var validationError = ValidateMemberRequest(request);
            if (validationError != null)
                return BadRequest(new { message = validationError });

            var relationshipError = await ValidateRelationships(request, familyTreeId);
            if (relationshipError != null)
                return BadRequest(new { message = relationshipError });

            var member = new Member
            {
                Id = Guid.NewGuid(),
                FamilyTreeId = familyTreeId,
                FullName = request.FullName,
                TabooName = request.TabooName,
                CourtesyName = request.CourtesyName,
                OtherNames = request.OtherNames,
                Gender = request.Gender,
                GenerationLevel = request.GenerationLevel,
                BirthOrder = request.BirthOrder,
                IsInLaw = request.IsInLaw,
                IsInfoVerified = request.IsInfoVerified,
                CreatedAt = DateTime.UtcNow,
                IsAlive = request.IsAlive,
                Biography = request.Biography,
                BirthDateSolar = CreateDate(request.BirthYear, request.BirthMonth, request.BirthDay),
                BirthMonth = request.BirthMonth,
                BirthDay = request.BirthDay,
                DeathDateSolar = CreateDate(request.DeathYear, request.DeathMonth, request.DeathDay),
                DeathMonth = request.DeathMonth,
                DeathDay = request.DeathDay,
                BirthDateLunar = request.BirthDateLunar,
                BirthLunarYear = request.BirthLunarYear,
                BirthLunarMonth = request.BirthLunarMonth,
                BirthLunarDay = request.BirthLunarDay,
                DeathDateLunar = request.DeathDateLunar,
                DeathLunarYear = request.DeathLunarYear,
                DeathLunarMonth = request.DeathLunarMonth,
                DeathLunarDay = request.DeathLunarDay,
                Note = request.Note,
                PhoneNumber = request.PhoneNumber,
                Occupation = request.Occupation,
                CurrentResidence = request.CurrentResidence,
                AvatarUrl = request.AvatarUrl,
            };

            await _context.Members.AddAsync(member);

            // Tạo mối quan hệ cha-mẹ nếu có
            if (request.FatherId.HasValue)
            {
                _context.ParentChildRelationships.Add(new ParentChildRelationship
                {
                    ParentId = request.FatherId.Value,
                    ChildId = member.Id,
                    FamilyTreeId = familyTreeId
                });
            }

            if (request.MotherId.HasValue)
            {
                _context.ParentChildRelationships.Add(new ParentChildRelationship
                {
                    ParentId = request.MotherId.Value,
                    ChildId = member.Id,
                    FamilyTreeId = familyTreeId
                });
            }

            // Tạo quan hệ vợ chồng nếu có
            if (request.SpouseId.HasValue)
            {
                var spouse = await _context.Members.FindAsync(request.SpouseId.Value);
                if (spouse != null)
                {
                    var (husbandId, wifeId) = member.Gender == 0
                        ? (member.Id, spouse.Id)
                        : (spouse.Id, member.Id);

                    _context.SpouseRelationships.Add(new SpouseRelationship
                    {
                        HusbandId = husbandId,
                        WifeId = wifeId,
                        FamilyTreeId = familyTreeId
                    });
                }
            }

            await _context.SaveChangesAsync();
            return Ok(new { message = "Thêm thành viên thành công.", id = member.Id });
        }

        [HttpPut("{id}")]
        [Authorize(Policy = "member_list.edit")]
        public async Task<IActionResult> UpdateMember(Guid id, [FromBody] CreateMemberRequest request)
        {
            var member = await _context.Members.FindAsync(id);
            if (member == null) return NotFound();
            if (request.IsAlive && await _context.DeceasedProfiles.AnyAsync(profile =>
                    profile.MemberId == id && profile.DeletedAt == null))
                return BadRequest(new { message = "Thành viên đang có hồ sơ mộ phần. Hãy lưu trữ hồ sơ trước khi chuyển trạng thái còn sống." });

            var validationError = ValidateMemberRequest(request);
            if (validationError != null)
                return BadRequest(new { message = validationError });

            member.FullName = request.FullName;
            member.TabooName = request.TabooName;
            member.CourtesyName = request.CourtesyName;
            member.OtherNames = request.OtherNames;
            member.Gender = request.Gender;
            member.GenerationLevel = request.GenerationLevel;
            member.BirthOrder = request.BirthOrder;
            member.IsInLaw = request.IsInLaw;
            member.IsInfoVerified = request.IsInfoVerified;
            member.IsAlive = request.IsAlive;
            member.Biography = request.Biography;
            member.BirthDateSolar = CreateDate(request.BirthYear, request.BirthMonth, request.BirthDay);
            member.BirthMonth = request.BirthMonth;
            member.BirthDay = request.BirthDay;
            member.DeathDateSolar = CreateDate(request.DeathYear, request.DeathMonth, request.DeathDay);
            member.DeathMonth = request.DeathMonth;
            member.DeathDay = request.DeathDay;
            member.BirthDateLunar = request.BirthDateLunar;
            member.BirthLunarYear = request.BirthLunarYear;
            member.BirthLunarMonth = request.BirthLunarMonth;
            member.BirthLunarDay = request.BirthLunarDay;
            member.DeathDateLunar = request.DeathDateLunar;
            member.DeathLunarYear = request.DeathLunarYear;
            member.DeathLunarMonth = request.DeathLunarMonth;
            member.DeathLunarDay = request.DeathLunarDay;
            member.Note = request.Note;
            member.PhoneNumber = request.PhoneNumber;
            member.Occupation = request.Occupation;
            member.CurrentResidence = request.CurrentResidence;
            member.AvatarUrl = request.AvatarUrl;

            await _context.SaveChangesAsync();
            return Ok(new { message = "Cập nhật thành viên thành công." });
        }

        private static string? ValidateMemberRequest(CreateMemberRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.FullName))
                return "Tên thành viên không được để trống.";

            if (request.Gender < 0 || request.Gender > 2)
                return "Giới tính không hợp lệ.";

            if (request.GenerationLevel < 1 || request.GenerationLevel > 30)
                return "Đời thứ phải nằm trong khoảng từ 1 đến 30.";

            if (request.BirthYear is < 1400 or > 2100)
                return "Năm sinh phải nằm trong khoảng từ 1400 đến 2100.";

            if (request.BirthMonth is < 1 or > 12 || request.BirthDay is < 1 or > 31)
                return "Ngày sinh dương lịch không hợp lệ.";

            if (!IsValidDate(request.BirthYear, request.BirthMonth, request.BirthDay))
                return "Ngày sinh dương lịch không tồn tại.";

            if (request.BirthLunarMonth is < 1 or > 12 || request.BirthLunarDay is < 1 or > 30)
                return "Ngày sinh âm lịch không hợp lệ.";

            if (request.DeathYear is < 1400 or > 2100)
                return "Năm mất phải nằm trong khoảng từ 1400 đến 2100.";

            if (request.DeathMonth is < 1 or > 12 || request.DeathDay is < 1 or > 31)
                return "Ngày mất dương lịch không hợp lệ.";

            if (!IsValidDate(request.DeathYear, request.DeathMonth, request.DeathDay))
                return "Ngày mất dương lịch không tồn tại.";

            if (request.DeathLunarMonth is < 1 or > 12 || request.DeathLunarDay is < 1 or > 30)
                return "Ngày mất âm lịch không hợp lệ.";

            if (request.IsAlive && request.DeathYear.HasValue)
                return "Thành viên còn sống không được có năm mất.";

            if (request.BirthYear.HasValue && request.DeathYear.HasValue && request.DeathYear < request.BirthYear)
                return "Năm mất không thể trước năm sinh.";

            return null;
        }

        private static DateTime? CreateDate(int? year, int? month, int? day)
        {
            if (!year.HasValue) return null;
            return new DateTime(year.Value, month ?? 1, day ?? 1);
        }

        private static bool IsValidDate(int? year, int? month, int? day)
        {
            if (!year.HasValue || !month.HasValue || !day.HasValue) return true;
            return DateTime.TryParse($"{year.Value:D4}-{month.Value:D2}-{day.Value:D2}", out _);
        }

        private async Task<string?> ValidateRelationships(CreateMemberRequest request, Guid familyTreeId)
        {
            var relationshipIds = new[] { request.FatherId, request.MotherId, request.SpouseId }
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();

            if (relationshipIds.Count == 0)
                return null;

            var existingIds = await _context.Members
                .Where(member => member.FamilyTreeId == familyTreeId && relationshipIds.Contains(member.Id))
                .Select(member => member.Id)
                .ToListAsync();

            if (existingIds.Count != relationshipIds.Count)
                return "Một hoặc nhiều thành viên trong quan hệ không thuộc cây gia phả hiện tại.";

            if (request.FatherId.HasValue && request.MotherId.HasValue && request.FatherId == request.MotherId)
                return "Cha và mẹ không thể là cùng một thành viên.";

            if (request.SpouseId.HasValue && request.SpouseId == request.FatherId)
                return "Vợ/chồng không thể đồng thời là cha của thành viên.";

            if (request.SpouseId.HasValue && request.SpouseId == request.MotherId)
                return "Vợ/chồng không thể đồng thời là mẹ của thành viên.";

            return null;
        }

        [HttpDelete("{id}")]
        [Authorize(Policy = "member_list.delete")]
        public async Task<IActionResult> DeleteMember(Guid id)
        {
            var member = await _context.Members.FindAsync(id);
            if (member == null) return NotFound();
            if (await _context.DeceasedProfiles.AnyAsync(profile => profile.MemberId == id))
                return Conflict(new { message = "Thành viên đang có hồ sơ mộ phần (kể cả hồ sơ đã lưu trữ). Hãy giữ lại thành viên để bảo toàn hồ sơ và quan hệ gia phả." });

            _context.Members.Remove(member);
            await _context.SaveChangesAsync();
            return Ok(new { message = "Đã xóa thành viên." });
        }

        [HttpPost("{id}/avatar")]
        [Authorize(Policy = "member_list.edit")]
        [RequestSizeLimit(5 * 1024 * 1024)]
        public async Task<IActionResult> UploadAvatar(Guid id, IFormFile file, [FromServices] IFileStorage storage)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;
            var member = await _context.Members.FirstOrDefaultAsync(item => item.Id == id && item.FamilyTreeId == familyTreeId);
            if (member == null) return NotFound(new { message = "Không tìm thấy thành viên." });
            if (file == null || file.Length == 0) return BadRequest(new { message = "Vui lòng chọn ảnh." });

            var allowedTypes = new[] { "image/jpeg", "image/png", "image/webp" };
            if (!allowedTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
                return BadRequest(new { message = "Chỉ hỗ trợ ảnh JPG, PNG hoặc WEBP." });

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            var relativeFolder = Path.Combine("uploads", "avatars", familyTreeId.ToString());
            var fileName = $"{id}{extension}";
            await using (var stream = file.OpenReadStream())
                await storage.SaveAsync($"{relativeFolder.Replace('\\', '/')}/{fileName}", stream, file.ContentType, HttpContext.RequestAborted);

            member.AvatarUrl = $"/{relativeFolder.Replace('\\', '/')}/{fileName}";
            await _context.SaveChangesAsync();
            return Ok(new { avatarUrl = member.AvatarUrl });
        }

        // GET /api/member/kinship?fromId=...&toId=... - Tính danh xưng
        [HttpGet("kinship")]
        [Authorize(Policy = "member_list.view")]
        public async Task<IActionResult> GetKinship([FromQuery] Guid fromId, [FromQuery] Guid toId)
        {
            var familyTreeId = _familyTreeService.FamilyTreeId;

            var members = await _context.Members
                .Where(m => m.FamilyTreeId == familyTreeId)
                .ToListAsync();

            if (!members.Any(member => member.Id == fromId) || !members.Any(member => member.Id == toId))
                return BadRequest(new { message = "Một hoặc cả hai thành viên không thuộc cây gia phả hiện tại." });

            var parentChildRels = await _context.ParentChildRelationships
                .Where(r => r.FamilyTreeId == familyTreeId)
                .ToListAsync();

            var spouseRels = await _context.SpouseRelationships
                .Where(r => r.FamilyTreeId == familyTreeId)
                .ToListAsync();

            var result = KinshipCalculator.Calculate(fromId, toId, members, parentChildRels, spouseRels);
            return Ok(result);
        }
    }
}
