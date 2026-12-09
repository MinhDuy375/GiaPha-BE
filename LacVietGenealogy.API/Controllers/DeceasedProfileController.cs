using LacVietGenealogy.API.Services;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

[ApiController]
[Route("api/deceased-profiles")]
[Authorize]
public sealed class DeceasedProfileController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTreeService;
    private readonly IFileStorage _storage;

    public DeceasedProfileController(
        AppDbContext context,
        ICurrentFamilyTreeService familyTreeService,
        IFileStorage storage)
    {
        _context = context;
        _familyTreeService = familyTreeService;
        _storage = storage;
    }

    /// <summary>Member details linked to a deceased profile.</summary>
    public sealed record DeceasedMemberRequest
    {
        [Required, StringLength(255)]
        public string FullName { get; init; } = string.Empty;
        public string? TabooName { get; init; }
        public string? CourtesyName { get; init; }
        public string? OtherNames { get; init; }
        [Range(0, 2)]
        public int Gender { get; init; }
        [Range(1, 30)]
        public int GenerationLevel { get; init; } = 1;
        public DateTime? BirthDateSolar { get; init; }
        public string? BirthDateLunar { get; init; }
        public int? BirthLunarYear { get; init; }
        public int? BirthLunarMonth { get; init; }
        public int? BirthLunarDay { get; init; }
        public DateTime? DeathDateSolar { get; init; }
        public string? DeathDateLunar { get; init; }
        public int? DeathLunarYear { get; init; }
        public int? DeathLunarMonth { get; init; }
        public int? DeathLunarDay { get; init; }
        public string? Biography { get; init; }
        public string? Note { get; init; }
        public Guid? FatherId { get; init; }
        public Guid? MotherId { get; init; }
        public Guid? SpouseId { get; init; }
    }

    /// <summary>Creates or updates a member's one-to-one grave profile.</summary>
    public sealed record DeceasedProfileRequest
    {
        public Guid? MemberId { get; init; }
        public DeceasedMemberRequest? NewMember { get; init; }
        public DeceasedMemberRequest? Member { get; init; }
        public string? PosthumousTitle { get; init; }
        public string? Obituary { get; init; }
        public string? FinalWish { get; init; }
        [StringLength(255)]
        public string? IncenseContactName { get; init; }
        [StringLength(50)]
        public string? IncenseContactPhone { get; init; }
        public DateTime? IntermentDate { get; init; }
        public DateTime? ReintermentDate { get; init; }
        [StringLength(100)]
        public string? GraveType { get; init; }
        [StringLength(100)]
        public string? GraveStatus { get; init; }
        [StringLength(100)]
        public string? Material { get; init; }
        [Range(typeof(decimal), "0", "999999.99")]
        public decimal? LengthMeters { get; init; }
        [Range(typeof(decimal), "0", "999999.99")]
        public decimal? WidthMeters { get; init; }
        [Range(typeof(decimal), "0", "999999.99")]
        public decimal? HeightMeters { get; init; }
        [StringLength(100)]
        public string? Orientation { get; init; }
        [StringLength(255)]
        public string? CemeteryName { get; init; }
        [StringLength(100)]
        public string? CemeteryArea { get; init; }
        [StringLength(100)]
        public string? RowName { get; init; }
        [StringLength(100)]
        public string? LotName { get; init; }
        [StringLength(100)]
        public string? GraveNumber { get; init; }
        [StringLength(255)]
        public string? LocationName { get; init; }
        public string? Notes { get; init; }
        [Range(typeof(decimal), "-90", "90")]
        public decimal? Latitude { get; init; }
        [Range(typeof(decimal), "-180", "180")]
        public decimal? Longitude { get; init; }
    }

    [HttpGet]
    [Authorize(Policy = "deceased_profile.view")]
    public async Task<IActionResult> GetProfiles([FromQuery] string? search, [FromQuery] int? generation, [FromQuery] string? graveStatus, CancellationToken cancellationToken)
    {
        var treeId = _familyTreeService.FamilyTreeId;
        var query = _context.DeceasedProfiles
            .AsNoTracking()
            .Where(profile => profile.FamilyTreeId == treeId && profile.DeletedAt == null);

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(profile => profile.Member.FullName.Contains(search) ||
                                           (profile.CemeteryName != null && profile.CemeteryName.Contains(search)));
        if (generation.HasValue)
            query = query.Where(profile => profile.Member.GenerationLevel == generation.Value);
        if (!string.IsNullOrWhiteSpace(graveStatus))
            query = query.Where(profile => profile.GraveStatus == graveStatus);

        var profiles = await query
            .OrderBy(profile => profile.Member.FullName)
            .Select(profile => new
            {
                Profile = profile,
                Member = profile.Member,
                profile.UpdatedByName
            })
            .ToListAsync(cancellationToken);

        return Ok(profiles.Select(item => ToResponse(item.Profile, item.Member)));
    }

    [HttpGet("available-members")]
    [Authorize(Policy = "deceased_profile.view")]
    public async Task<IActionResult> GetAvailableMembers([FromQuery] string? search, CancellationToken cancellationToken)
    {
        var treeId = _familyTreeService.FamilyTreeId;
        var members = await _context.Members
            .AsNoTracking()
            .Where(member => member.FamilyTreeId == treeId)
            .Where(member => !_context.DeceasedProfiles.Any(profile =>
                profile.MemberId == member.Id && profile.DeletedAt == null))
            .Where(member => string.IsNullOrWhiteSpace(search) || member.FullName.Contains(search))
            .OrderBy(member => member.FullName)
            .Select(member => new
            {
                member.Id,
                member.FullName,
                member.TabooName,
                member.CourtesyName,
                member.OtherNames,
                member.Gender,
                member.GenerationLevel,
                member.AvatarUrl,
                member.BirthDateSolar,
                member.BirthDateLunar,
                member.BirthLunarYear,
                member.BirthLunarMonth,
                member.BirthLunarDay,
                member.DeathDateSolar,
                member.DeathDateLunar,
                member.DeathLunarYear,
                member.DeathLunarMonth,
                member.DeathLunarDay,
                member.Biography,
                member.Note
            })
            .ToListAsync(cancellationToken);

        return Ok(members);
    }

    [HttpGet("family-members")]
    [Authorize(Policy = "deceased_profile.view")]
    public async Task<IActionResult> GetFamilyMembers(CancellationToken cancellationToken)
    {
        var treeId = _familyTreeService.FamilyTreeId;
        var members = await _context.Members
            .AsNoTracking()
            .Where(member => member.FamilyTreeId == treeId)
            .OrderBy(member => member.GenerationLevel)
            .ThenBy(member => member.FullName)
            .Select(member => new
            {
                member.Id,
                member.FullName,
                member.TabooName,
                member.CourtesyName,
                member.OtherNames,
                member.Gender,
                member.GenerationLevel,
                member.IsAlive,
                member.AvatarUrl,
                member.BirthDateSolar,
                member.BirthDateLunar,
                member.BirthLunarYear,
                member.BirthLunarMonth,
                member.BirthLunarDay,
                member.DeathDateSolar,
                member.DeathDateLunar,
                member.DeathLunarYear,
                member.DeathLunarMonth,
                member.DeathLunarDay,
                member.Biography,
                member.Note
            })
            .ToListAsync(cancellationToken);
        return Ok(members);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "deceased_profile.view")]
    public async Task<IActionResult> GetProfile(Guid id, CancellationToken cancellationToken)
    {
        var profile = await GetActiveProfile(id, cancellationToken);
        return profile == null ? NotFound() : Ok(await ToDetailResponse(profile, cancellationToken));
    }

    [HttpPost]
    [Authorize(Policy = "deceased_profile.manage")]
    public async Task<IActionResult> CreateProfile([FromBody] DeceasedProfileRequest request, CancellationToken cancellationToken)
    {
        var profileValidationError = ValidateProfile(request);
        if (profileValidationError != null)
            return BadRequest(new { message = profileValidationError });

        if ((request.MemberId.HasValue && request.NewMember != null) ||
            (!request.MemberId.HasValue && request.NewMember == null))
            return BadRequest(new { message = "Hãy chọn một thành viên đã mất hoặc nhập thông tin thành viên mới." });

        var treeId = _familyTreeService.FamilyTreeId;
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        Member? member;

        if (request.MemberId.HasValue)
        {
            member = await _context.Members.FirstOrDefaultAsync(
                item => item.Id == request.MemberId.Value && item.FamilyTreeId == treeId,
                cancellationToken);
            if (member == null)
                return BadRequest(new { message = "Thành viên không tồn tại trong gia phả hiện tại." });
            if (request.Member != null)
            {
                var validationError = ValidateMember(request.Member);
                if (validationError != null)
                    return BadRequest(new { message = validationError });
                ApplyMember(member, request.Member);
            }
            member.IsAlive = false;
        }
        else
        {
            var validationError = ValidateMember(request.NewMember!);
            if (validationError != null)
                return BadRequest(new { message = validationError });

            var relationshipError = await ValidateRelationships(request.NewMember!, treeId, cancellationToken);
            if (relationshipError != null)
                return BadRequest(new { message = relationshipError });

            member = CreateMember(request.NewMember!, treeId);
            _context.Members.Add(member);
            await AddRelationships(request.NewMember!, member, treeId, cancellationToken);
        }

        var profile = await _context.DeceasedProfiles
            .FirstOrDefaultAsync(item => item.MemberId == member.Id, cancellationToken);
        if (profile != null && profile.DeletedAt == null)
            return Conflict(new { message = "Thành viên này đã có hồ sơ mộ phần." });
        if (profile == null)
        {
            profile = new DeceasedProfile { MemberId = member.Id, FamilyTreeId = treeId };
            _context.DeceasedProfiles.Add(profile);
        }

        profile.DeletedAt = null;
        ApplyRequest(profile, request);
        await SetUpdatedBy(profile, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(nameof(GetProfile), new { id = profile.Id }, ToResponse(profile, member));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "deceased_profile.manage")]
    public async Task<IActionResult> UpdateProfile(Guid id, [FromBody] DeceasedProfileRequest request, CancellationToken cancellationToken)
    {
        var profileValidationError = ValidateProfile(request);
        if (profileValidationError != null)
            return BadRequest(new { message = profileValidationError });

        var profile = await GetActiveProfile(id, cancellationToken);
        if (profile == null) return NotFound();
        if (request.MemberId.HasValue || request.NewMember != null)
            return BadRequest(new { message = "Không thể thay đổi thành viên đã liên kết với hồ sơ này." });

        if (request.Member != null)
        {
            var validationError = ValidateMember(request.Member);
            if (validationError != null)
                return BadRequest(new { message = validationError });
            ApplyMember(profile.Member, request.Member);
        }

        ApplyRequest(profile, request);
        await SetUpdatedBy(profile, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(profile, profile.Member));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "deceased_profile.manage")]
    public async Task<IActionResult> DeleteProfile(Guid id, CancellationToken cancellationToken)
    {
        var profile = await GetActiveProfile(id, cancellationToken);
        if (profile == null) return NotFound();

        profile.DeletedAt = DateTime.UtcNow;
        await SetUpdatedBy(profile, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/images")]
    [Authorize(Policy = "deceased_profile.manage")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(Guid id, IFormFile file, [FromForm] string? caption, CancellationToken cancellationToken)
    {
        var profile = await GetActiveProfile(id, cancellationToken);
        if (profile == null) return NotFound();
        if (file == null || file.Length == 0) return BadRequest(new { message = "Vui lòng chọn ảnh." });
        if (!new[] { "image/jpeg", "image/png", "image/webp", "image/gif" }.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
            return BadRequest(new { message = "Định dạng ảnh không được hỗ trợ." });

        var treeId = _familyTreeService.FamilyTreeId;
        var limitError = await GalleryImageLimits.CheckAsync(_context, treeId, cancellationToken: cancellationToken);
        if (limitError != null) return BadRequest(new { message = limitError });
        var folder = Path.Combine("uploads", "gallery", treeId.ToString());
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var imageId = Guid.NewGuid();
        var fileName = $"{imageId}{extension}";
        await using (var stream = file.OpenReadStream())
            await _storage.SaveAsync($"{folder.Replace('\\', '/')}/{fileName}", stream, file.ContentType, cancellationToken);

        var image = new GalleryImage
        {
            Id = imageId,
            FamilyTreeId = treeId,
            MemberId = profile.MemberId,
            FileName = Path.GetFileName(file.FileName),
            FileUrl = $"/{folder.Replace('\\', '/')}/{fileName}",
            Caption = caption?.Trim()
        };
        _context.GalleryImages.Add(image);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { image.Id, image.FileUrl, image.Caption });
    }

    [HttpDelete("{id:guid}/images/{imageId:guid}")]
    [Authorize(Policy = "deceased_profile.manage")]
    public async Task<IActionResult> DeleteImage(Guid id, Guid imageId, CancellationToken cancellationToken)
    {
        var profile = await GetActiveProfile(id, cancellationToken);
        if (profile == null) return NotFound();
        var image = await _context.GalleryImages.FirstOrDefaultAsync(item =>
            item.Id == imageId && item.MemberId == profile.MemberId, cancellationToken);
        if (image == null) return NotFound();
        _context.GalleryImages.Remove(image);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/avatar")]
    [Authorize(Policy = "deceased_profile.manage")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> UploadAvatar(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        var profile = await GetActiveProfile(id, cancellationToken);
        if (profile == null) return NotFound();
        if (file == null || file.Length == 0) return BadRequest(new { message = "Vui lòng chọn ảnh." });
        if (!new[] { "image/jpeg", "image/png", "image/webp" }.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
            return BadRequest(new { message = "Chỉ hỗ trợ ảnh JPG, PNG hoặc WEBP." });

        var treeId = _familyTreeService.FamilyTreeId;
        var folder = Path.Combine("uploads", "avatars", treeId.ToString());
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{profile.MemberId}{extension}";
        await using (var stream = file.OpenReadStream())
            await _storage.SaveAsync($"{folder.Replace('\\', '/')}/{fileName}", stream, file.ContentType, cancellationToken);
        profile.Member.AvatarUrl = $"/{folder.Replace('\\', '/')}/{fileName}";
        await SetUpdatedBy(profile, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { avatarUrl = profile.Member.AvatarUrl });
    }

    private Task<DeceasedProfile?> GetActiveProfile(Guid id, CancellationToken cancellationToken) =>
        _context.DeceasedProfiles
            .Include(item => item.Member)
            .FirstOrDefaultAsync(item =>
                item.Id == id &&
                item.FamilyTreeId == _familyTreeService.FamilyTreeId &&
                item.DeletedAt == null,
                cancellationToken);

    private async Task<object> ToDetailResponse(DeceasedProfile profile, CancellationToken cancellationToken)
    {
        var images = await _context.GalleryImages
            .Where(image => image.FamilyTreeId == profile.FamilyTreeId && image.MemberId == profile.MemberId)
            .OrderByDescending(image => image.CreatedAt)
            .Select(image => new { image.Id, image.FileUrl, image.FileName, image.Caption, image.CreatedAt })
            .ToListAsync(cancellationToken);
        return new { Profile = ToResponse(profile, profile.Member), Images = images };
    }

    private static object ToResponse(DeceasedProfile profile, Member member) => new
    {
        profile.Id,
        profile.MemberId,
        Member = new
        {
            member.Id,
            member.FullName,
            member.TabooName,
            member.CourtesyName,
            member.OtherNames,
            member.Gender,
            member.GenerationLevel,
            member.BirthDateSolar,
            member.BirthDateLunar,
            member.BirthLunarYear,
            member.BirthLunarMonth,
            member.BirthLunarDay,
            member.DeathDateSolar,
            member.DeathDateLunar,
            member.DeathLunarYear,
            member.DeathLunarMonth,
            member.DeathLunarDay,
            member.AvatarUrl,
            member.Biography,
            member.Note
        },
        profile.PosthumousTitle,
        profile.Obituary,
        profile.FinalWish,
        profile.IncenseContactName,
        profile.IncenseContactPhone,
        profile.IntermentDate,
        profile.ReintermentDate,
        profile.GraveType,
        profile.GraveStatus,
        profile.Material,
        profile.LengthMeters,
        profile.WidthMeters,
        profile.HeightMeters,
        profile.Orientation,
        profile.CemeteryName,
        profile.CemeteryArea,
        profile.RowName,
        profile.LotName,
        profile.GraveNumber,
        profile.LocationName,
        profile.Notes,
        profile.Latitude,
        profile.Longitude,
        profile.UpdatedByName,
        profile.UpdatedAt
    };

    private static void ApplyRequest(DeceasedProfile profile, DeceasedProfileRequest request)
    {
        profile.PosthumousTitle = Normalize(request.PosthumousTitle);
        profile.Obituary = Normalize(request.Obituary);
        profile.FinalWish = Normalize(request.FinalWish);
        profile.IncenseContactName = Normalize(request.IncenseContactName);
        profile.IncenseContactPhone = Normalize(request.IncenseContactPhone);
        profile.IntermentDate = request.IntermentDate?.Date;
        profile.ReintermentDate = request.ReintermentDate?.Date;
        profile.GraveType = Normalize(request.GraveType);
        profile.GraveStatus = Normalize(request.GraveStatus);
        profile.Material = Normalize(request.Material);
        profile.LengthMeters = request.LengthMeters;
        profile.WidthMeters = request.WidthMeters;
        profile.HeightMeters = request.HeightMeters;
        profile.Orientation = Normalize(request.Orientation);
        profile.CemeteryName = Normalize(request.CemeteryName);
        profile.CemeteryArea = Normalize(request.CemeteryArea);
        profile.RowName = Normalize(request.RowName);
        profile.LotName = Normalize(request.LotName);
        profile.GraveNumber = Normalize(request.GraveNumber);
        profile.LocationName = Normalize(request.LocationName);
        profile.Notes = Normalize(request.Notes);
        profile.Latitude = request.Latitude;
        profile.Longitude = request.Longitude;
    }

    private async Task SetUpdatedBy(DeceasedProfile profile, CancellationToken cancellationToken)
    {
        profile.UpdatedAt = DateTime.UtcNow;
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return;
        profile.UpdatedByUserId = userId;
        profile.UpdatedByName = await _context.Users
            .Where(user => user.Id == userId)
            .Select(user => user.FullName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<string?> ValidateRelationships(DeceasedMemberRequest request, Guid treeId, CancellationToken cancellationToken)
    {
        var relatedIds = new[] { request.FatherId, request.MotherId, request.SpouseId }
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        if (relatedIds.Count == 0) return null;

        var existingIds = await _context.Members
            .Where(member => member.FamilyTreeId == treeId && relatedIds.Contains(member.Id))
            .Select(member => member.Id)
            .ToListAsync(cancellationToken);
        if (existingIds.Count != relatedIds.Count)
            return "Một hoặc nhiều thành viên trong quan hệ không thuộc gia phả hiện tại.";
        if (request.FatherId.HasValue && request.FatherId == request.MotherId)
            return "Cha và mẹ không thể là cùng một thành viên.";
        if (request.SpouseId.HasValue && (request.SpouseId == request.FatherId || request.SpouseId == request.MotherId))
            return "Vợ/chồng không thể đồng thời là cha hoặc mẹ.";
        return null;
    }

    private async Task AddRelationships(DeceasedMemberRequest request, Member member, Guid treeId, CancellationToken cancellationToken)
    {
        if (request.FatherId.HasValue)
            _context.ParentChildRelationships.Add(new ParentChildRelationship
            {
                ParentId = request.FatherId.Value,
                ChildId = member.Id,
                FamilyTreeId = treeId
            });
        if (request.MotherId.HasValue)
            _context.ParentChildRelationships.Add(new ParentChildRelationship
            {
                ParentId = request.MotherId.Value,
                ChildId = member.Id,
                FamilyTreeId = treeId
            });
        if (!request.SpouseId.HasValue) return;

        var spouse = await _context.Members.FirstOrDefaultAsync(
            item => item.Id == request.SpouseId.Value && item.FamilyTreeId == treeId,
            cancellationToken);
        if (spouse == null) return;
        var (husbandId, wifeId) = member.Gender == 0
            ? (member.Id, spouse.Id)
            : (spouse.Id, member.Id);
        _context.SpouseRelationships.Add(new SpouseRelationship
        {
            HusbandId = husbandId,
            WifeId = wifeId,
            FamilyTreeId = treeId
        });
    }

    private static Member CreateMember(DeceasedMemberRequest request, Guid treeId)
    {
        var member = new Member { FamilyTreeId = treeId };
        ApplyMember(member, request);
        member.IsAlive = false;
        member.IsInLaw = false;
        return member;
    }

    private static void ApplyMember(Member member, DeceasedMemberRequest request)
    {
        member.FullName = request.FullName.Trim();
        member.TabooName = Normalize(request.TabooName);
        member.CourtesyName = Normalize(request.CourtesyName);
        member.OtherNames = Normalize(request.OtherNames);
        member.Gender = request.Gender;
        member.GenerationLevel = request.GenerationLevel;
        member.BirthDateSolar = request.BirthDateSolar?.Date;
        member.BirthMonth = request.BirthDateSolar?.Month;
        member.BirthDay = request.BirthDateSolar?.Day;
        member.BirthDateLunar = Normalize(request.BirthDateLunar);
        member.BirthLunarYear = request.BirthLunarYear;
        member.BirthLunarMonth = request.BirthLunarMonth;
        member.BirthLunarDay = request.BirthLunarDay;
        member.DeathDateSolar = request.DeathDateSolar?.Date;
        member.DeathMonth = request.DeathDateSolar?.Month;
        member.DeathDay = request.DeathDateSolar?.Day;
        member.DeathDateLunar = Normalize(request.DeathDateLunar);
        member.DeathLunarYear = request.DeathLunarYear;
        member.DeathLunarMonth = request.DeathLunarMonth;
        member.DeathLunarDay = request.DeathLunarDay;
        member.Biography = Normalize(request.Biography);
        member.Note = Normalize(request.Note);
        member.IsAlive = false;
    }

    private static string? ValidateMember(DeceasedMemberRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.FullName))
            return "Họ tên thành viên không được để trống.";
        if (request.FullName.Length > 255)
            return "Họ tên không được vượt quá 255 ký tự.";
        if (request.Gender is < 0 or > 2)
            return "Giới tính không hợp lệ.";
        if (request.GenerationLevel is < 1 or > 30)
            return "Đời thứ phải nằm trong khoảng từ 1 đến 30.";
        if (request.BirthDateSolar.HasValue && request.DeathDateSolar.HasValue &&
            request.DeathDateSolar.Value.Date < request.BirthDateSolar.Value.Date)
            return "Ngày mất không thể trước ngày sinh.";
        if (request.BirthLunarMonth is < 1 or > 12 || request.BirthLunarDay is < 1 or > 30 ||
            request.DeathLunarMonth is < 1 or > 12 || request.DeathLunarDay is < 1 or > 30)
            return "Ngày âm lịch không hợp lệ.";
        return null;
    }

    private static string? ValidateProfile(DeceasedProfileRequest request)
    {
        if (request.Latitude.HasValue != request.Longitude.HasValue)
            return "Cần nhập đồng thời cả vĩ độ và kinh độ.";
        if (request.Latitude is < -90 or > 90 || request.Longitude is < -180 or > 180)
            return "Tọa độ GPS không hợp lệ.";
        if (request.LengthMeters is < 0 or > 999999.99m ||
            request.WidthMeters is < 0 or > 999999.99m ||
            request.HeightMeters is < 0 or > 999999.99m)
            return "Kích thước mộ phải từ 0 đến 999999,99 mét.";
        return null;
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
