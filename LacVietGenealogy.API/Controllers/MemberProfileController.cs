using System.ComponentModel.DataAnnotations;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>
/// Trang hồ sơ thành viên: thông tin chung, quan hệ gia đình, tên gọi, liên lạc - mạng xã hội,
/// sự nghiệp (timeline) và ghi chú.
/// </summary>
[ApiController]
[Route("api/member-profiles/{memberId:guid}")]
[Authorize]
public sealed class MemberProfileController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTreeService;

    public MemberProfileController(AppDbContext context, ICurrentFamilyTreeService familyTreeService)
    {
        _context = context;
        _familyTreeService = familyTreeService;
    }

    [HttpGet]
    [Authorize(Policy = "member_list.view")]
    public async Task<IActionResult> GetProfile(Guid memberId, CancellationToken cancellationToken)
    {
        var member = await _context.Members.AsNoTracking().FirstOrDefaultAsync(item => item.Id == memberId, cancellationToken);
        if (member == null) return NotFound();

        var parentRelations = await _context.ParentChildRelationships.AsNoTracking()
            .Where(relation => relation.ChildId == memberId)
            .Select(relation => new { relation.ParentId, relation.RelationshipType })
            .ToListAsync(cancellationToken);
        var parentIds = parentRelations.Select(relation => relation.ParentId).ToList();

        var childRelations = await _context.ParentChildRelationships.AsNoTracking()
            .Where(relation => relation.ParentId == memberId)
            .Select(relation => new { relation.ChildId, relation.RelationshipType, relation.ChildOrder })
            .ToListAsync(cancellationToken);

        var siblingIds = await _context.ParentChildRelationships.AsNoTracking()
            .Where(relation => parentIds.Contains(relation.ParentId) && relation.ChildId != memberId)
            .Select(relation => relation.ChildId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var spouseRelations = await _context.SpouseRelationships.AsNoTracking()
            .Where(relation => relation.HusbandId == memberId || relation.WifeId == memberId)
            .Select(relation => new { SpouseId = relation.HusbandId == memberId ? relation.WifeId : relation.HusbandId, relation.MarriageOrder })
            .ToListAsync(cancellationToken);

        var relatedIds = parentIds
            .Concat(childRelations.Select(relation => relation.ChildId))
            .Concat(siblingIds)
            .Concat(spouseRelations.Select(relation => relation.SpouseId))
            .Distinct()
            .ToList();
        var related = await _context.Members.AsNoTracking()
            .Where(item => relatedIds.Contains(item.Id))
            .Select(item => new
            {
                item.Id,
                item.FullName,
                item.Gender,
                item.GenerationLevel,
                item.IsAlive,
                item.IsInLaw,
                item.AvatarUrl,
                item.BirthOrder,
                BirthYear = item.BirthDateSolar.HasValue ? (int?)item.BirthDateSolar.Value.Year : item.BirthLunarYear,
                DeathYear = item.DeathDateSolar.HasValue ? (int?)item.DeathDateSolar.Value.Year : item.DeathLunarYear
            })
            .ToDictionaryAsync(item => item.Id, cancellationToken);

        var careers = await _context.MemberCareers.AsNoTracking()
            .Where(item => item.MemberId == memberId)
            .OrderBy(item => item.StartDate == null)
            .ThenBy(item => item.StartDate)
            .ThenBy(item => item.CreatedAt)
            .Select(item => new { item.Id, item.Type, item.Title, item.Organization, item.StartDate, item.EndDate, item.Description })
            .ToListAsync(cancellationToken);

        var socialLinks = await _context.MemberSocialLinks.AsNoTracking()
            .Where(item => item.MemberId == memberId)
            .OrderBy(item => item.SortOrder)
            .Select(item => new { item.Id, item.Platform, item.Url })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            Member = new
            {
                member.Id,
                member.FullName,
                member.TabooName,
                member.CourtesyName,
                member.OtherNames,
                member.Nickname,
                member.Gender,
                member.GenerationLevel,
                member.BirthOrder,
                member.IsInLaw,
                member.IsInfoVerified,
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
                member.Email,
                member.Occupation,
                member.CurrentResidence,
                member.Hometown
            },
            Parents = parentRelations.Where(relation => related.ContainsKey(relation.ParentId))
                .Select(relation => new { Person = related[relation.ParentId], Adopted = relation.RelationshipType == 1 })
                .OrderBy(item => item.Person.Gender),
            Spouses = spouseRelations.Where(relation => related.ContainsKey(relation.SpouseId))
                .OrderBy(relation => relation.MarriageOrder)
                .Select(relation => new { Person = related[relation.SpouseId], Order = relation.MarriageOrder }),
            Children = childRelations.Where(relation => related.ContainsKey(relation.ChildId))
                .Select(relation => new { Person = related[relation.ChildId], Adopted = relation.RelationshipType == 1, Order = related[relation.ChildId].BirthOrder ?? relation.ChildOrder })
                .OrderBy(item => item.Order).ThenBy(item => item.Person.FullName),
            Siblings = siblingIds.Where(related.ContainsKey).Select(id => related[id])
                .OrderBy(item => item.BirthOrder ?? int.MaxValue).ThenBy(item => item.BirthYear ?? int.MaxValue),
            Careers = careers,
            SocialLinks = socialLinks
        });
    }

    public sealed record NamesRequest
    {
        [StringLength(255)] public string? TabooName { get; init; }
        [StringLength(255)] public string? CourtesyName { get; init; }
        [StringLength(255)] public string? OtherNames { get; init; }
        [StringLength(255)] public string? Nickname { get; init; }
    }

    [HttpPut("names")]
    [Authorize(Policy = "member_list.edit")]
    public async Task<IActionResult> UpdateNames(Guid memberId, [FromBody] NamesRequest request, CancellationToken cancellationToken)
    {
        var member = await _context.Members.FirstOrDefaultAsync(item => item.Id == memberId, cancellationToken);
        if (member == null) return NotFound();
        member.TabooName = Normalize(request.TabooName);
        member.CourtesyName = Normalize(request.CourtesyName);
        member.OtherNames = Normalize(request.OtherNames);
        member.Nickname = Normalize(request.Nickname);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed record SocialLinkRequest
    {
        [Required, StringLength(30)] public string Platform { get; init; } = string.Empty;
        [Required, StringLength(1000)] public string Url { get; init; } = string.Empty;
    }

    public sealed record ContactRequest
    {
        [StringLength(50)] public string? PhoneNumber { get; init; }
        [StringLength(255)] public string? Email { get; init; }
        [StringLength(500)] public string? Hometown { get; init; }
        public string? CurrentResidence { get; init; }
        public List<SocialLinkRequest> SocialLinks { get; init; } = new();
    }

    [HttpPut("contact")]
    [Authorize(Policy = "member_list.edit")]
    public async Task<IActionResult> UpdateContact(Guid memberId, [FromBody] ContactRequest request, CancellationToken cancellationToken)
    {
        var member = await _context.Members.FirstOrDefaultAsync(item => item.Id == memberId, cancellationToken);
        if (member == null) return NotFound();
        var email = Normalize(request.Email);
        if (email != null && !new EmailAddressAttribute().IsValid(email))
            return BadRequest(new { message = "Email không hợp lệ." });
        var links = request.SocialLinks.Where(link => !string.IsNullOrWhiteSpace(link.Url)).ToList();
        if (links.Count > 20) return BadRequest(new { message = "Tối đa 20 tài khoản mạng xã hội." });
        if (links.Any(link => string.IsNullOrWhiteSpace(link.Platform)))
            return BadRequest(new { message = "Vui lòng chọn loại mạng xã hội." });

        member.PhoneNumber = Normalize(request.PhoneNumber);
        member.Email = email;
        member.Hometown = Normalize(request.Hometown);
        member.CurrentResidence = Normalize(request.CurrentResidence);

        var existing = await _context.MemberSocialLinks.Where(item => item.MemberId == memberId).ToListAsync(cancellationToken);
        _context.MemberSocialLinks.RemoveRange(existing);
        for (var index = 0; index < links.Count; index++)
        {
            _context.MemberSocialLinks.Add(new MemberSocialLink
            {
                FamilyTreeId = member.FamilyTreeId,
                MemberId = memberId,
                Platform = links[index].Platform.Trim(),
                Url = links[index].Url.Trim(),
                SortOrder = index
            });
        }
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed record NotesRequest
    {
        public string? Biography { get; init; }
        public string? Note { get; init; }
    }

    [HttpPut("notes")]
    [Authorize(Policy = "member_list.edit")]
    public async Task<IActionResult> UpdateNotes(Guid memberId, [FromBody] NotesRequest request, CancellationToken cancellationToken)
    {
        var member = await _context.Members.FirstOrDefaultAsync(item => item.Id == memberId, cancellationToken);
        if (member == null) return NotFound();
        member.Biography = Normalize(request.Biography);
        member.Note = Normalize(request.Note);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed record CareerRequest
    {
        [StringLength(30)] public string? Type { get; init; }
        [Required, StringLength(255)] public string Title { get; init; } = string.Empty;
        [StringLength(255)] public string? Organization { get; init; }
        public DateTime? StartDate { get; init; }
        public DateTime? EndDate { get; init; }
        public string? Description { get; init; }
    }

    [HttpPost("careers")]
    [Authorize(Policy = "member_list.edit")]
    public async Task<IActionResult> CreateCareer(Guid memberId, [FromBody] CareerRequest request, CancellationToken cancellationToken)
    {
        var member = await _context.Members.AsNoTracking().FirstOrDefaultAsync(item => item.Id == memberId, cancellationToken);
        if (member == null) return NotFound();
        var error = ValidateCareer(request);
        if (error != null) return BadRequest(new { message = error });
        var career = new MemberCareer { FamilyTreeId = member.FamilyTreeId, MemberId = memberId };
        ApplyCareer(career, request);
        _context.MemberCareers.Add(career);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { career.Id });
    }

    [HttpPut("careers/{careerId:guid}")]
    [Authorize(Policy = "member_list.edit")]
    public async Task<IActionResult> UpdateCareer(Guid memberId, Guid careerId, [FromBody] CareerRequest request, CancellationToken cancellationToken)
    {
        var career = await _context.MemberCareers.FirstOrDefaultAsync(item => item.Id == careerId && item.MemberId == memberId, cancellationToken);
        if (career == null) return NotFound();
        var error = ValidateCareer(request);
        if (error != null) return BadRequest(new { message = error });
        ApplyCareer(career, request);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("careers/{careerId:guid}")]
    [Authorize(Policy = "member_list.edit")]
    public async Task<IActionResult> DeleteCareer(Guid memberId, Guid careerId, CancellationToken cancellationToken)
    {
        var career = await _context.MemberCareers.FirstOrDefaultAsync(item => item.Id == careerId && item.MemberId == memberId, cancellationToken);
        if (career == null) return NotFound();
        _context.MemberCareers.Remove(career);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static string? ValidateCareer(CareerRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title)) return "Vui lòng nhập tiêu đề mốc.";
        if (request.StartDate.HasValue && request.EndDate.HasValue && request.EndDate.Value.Date < request.StartDate.Value.Date)
            return "Ngày kết thúc không thể trước ngày bắt đầu.";
        return null;
    }

    private static void ApplyCareer(MemberCareer career, CareerRequest request)
    {
        career.Type = string.IsNullOrWhiteSpace(request.Type) ? "work" : request.Type.Trim();
        career.Title = request.Title.Trim();
        career.Organization = Normalize(request.Organization);
        career.StartDate = request.StartDate?.Date;
        career.EndDate = request.EndDate?.Date;
        career.Description = Normalize(request.Description);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
