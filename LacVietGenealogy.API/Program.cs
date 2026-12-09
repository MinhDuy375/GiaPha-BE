using System.Text;
using LacVietGenealogy.API.Authorization;
using LacVietGenealogy.API.Services;
using LacVietGenealogy.API.Services.Interfaces;
using LacVietGenealogy.API.Services.Messaging;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using LacVietGenealogy.Infrastructure.Services;
using LacVietGenealogy.Infrastructure.Services.Storage;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddHttpClient(nameof(GeminiAIService));
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "Lac Viet Genealogy API", Version = "v1" });

    // Thêm định nghĩa bảo mật JWT vào Swagger
    c.AddSecurityDefinition("Bearer", new()
    {
        Description = "JWT Authorization header sử dụng scheme Bearer. Ví dụ: 'Bearer your_token_here'",
        Name = "Authorization",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new()
    {
        {
            new()
            {
                Reference = new()
                {
                    Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// DI Services
builder.Services.AddScoped<CurrentFamilyTreeService>();
builder.Services.AddScoped<ICurrentFamilyTreeService>(sp => sp.GetRequiredService<CurrentFamilyTreeService>());
builder.Services.AddScoped<IGenealogyService, GenealogyService>();
builder.Services.AddScoped<IAIService, GeminiAIService>();
builder.Services.AddScoped<IHelpService, HelpService>();
builder.Services.AddScoped<IChatService, ChatService>();
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddScoped<DbSeeder>();
builder.Services.AddScoped<FinanceService>();

// Lưu file: "Local" (ổ đĩa, mặc định) hoặc "R2" (Cloudflare R2, cho host không có ổ đĩa bền như Render free)
var storageProvider = builder.Configuration["Storage:Provider"] ?? "Local";
if (storageProvider.Equals("R2", StringComparison.OrdinalIgnoreCase))
{
    var r2Options = builder.Configuration.GetSection("Storage:R2").Get<R2StorageOptions>() ?? new R2StorageOptions();
    builder.Services.AddSingleton<IFileStorage>(_ => new R2FileStorage(r2Options));
}
else
{
    builder.Services.AddSingleton<IFileStorage>(sp =>
    {
        var env = sp.GetRequiredService<IWebHostEnvironment>();
        return new LocalFileStorage(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), env.ContentRootPath);
    });
}

// Nhắn tin nội bộ dòng họ (SignalR)
builder.Services.AddSignalR();
builder.Services.AddSingleton<MessagingConnectionRegistry>();
builder.Services.AddSingleton<MessagingFileStore>();
builder.Services.AddSingleton<MessagingNotifier>();
builder.Services.AddScoped<MessagingService>();

// Config Database Connection
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString, new MySqlServerVersion(new Version(8, 4, 8))));

// Authentication & JWT Config
var jwtSecret = builder.Configuration["Jwt:Secret"]
    ?? throw new InvalidOperationException("Jwt:Secret is not configured.");
var key = Encoding.UTF8.GetBytes(jwtSecret);

builder.Services.AddHealthChecks().AddMySql(connectionString!, name: "mysql", failureStatus: HealthStatus.Unhealthy);
builder.Services.AddHttpContextAccessor();

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(key),
        ValidateIssuer = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidateAudience = true,
        ValidAudience = builder.Configuration["Jwt:Audience"],
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
    // WebSocket không gửi được header Authorization -> SignalR truyền token qua query string
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                context.Token = accessToken;
            return Task.CompletedTask;
        }
    };
});

// Dynamic Permission Policies
var permissionsList = new[]
{
    "member_list.view", "member_list.create", "member_list.edit", "member_list.delete",
    "tree_view.view", "tree_view.export",
    "event.view", "event.manage",
    "kinship.view", "gallery.view", "gallery.manage",
    "relationship.view", "relationship.manage", "statistics.view",
    "membership.view", "membership.manage", "membership.code.view",
    "role_group.view", "role_group.manage",
    "user.view", "user.manage",
    "import_export.view", "family_info.view", "family_info.edit",
    "chatbot.view", "chatbot.manage",
    "deceased_profile.view", "deceased_profile.manage",
    "ancestral_hall.view", "ancestral_hall.manage",
    "tree_builder.view",
    "family_history.view", "family_history.manage",
    "family_document.view", "family_document.manage",
    "finance_fund.view", "finance_fund.manage",
    "finance_campaign.view", "finance_campaign.manage",
    "finance_income.view", "finance_income.manage",
    "finance_expense.view", "finance_expense.manage", "finance_expense.approve",
    "finance_report.view", "finance_ledger.view",
    "finance_period.close", "finance_period.reopen",
    "messaging.use", "messaging.manage"
};

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("system_admin", policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new SystemAdminRequirement()));
    foreach (var perm in permissionsList)
    {
        options.AddPolicy(perm, policy => policy.Requirements.Add(new PermissionRequirement(perm)));
    }
});

builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddScoped<IAuthorizationHandler, SystemAdminHandler>();

// CORS Config
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend",
        policy => policy
            .WithOrigins(new[]
            {
                "http://localhost:5173",
                "http://localhost:5174",
                "https://giapha-fe.onrender.com",
                "capacitor://localhost",
                "https://localhost",
                "http://localhost:3000"
            }.Concat(
                // Thêm domain FE khi deploy, phân tách bằng dấu phẩy. VD: Cors__ExtraOrigins=https://lacvietgiapha.pages.dev
                (builder.Configuration["Cors:ExtraOrigins"] ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(origin => origin.TrimEnd('/'))
            ).ToArray())
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials());
});

var app = builder.Build();

var avatarRoot = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "uploads", "avatars");
Directory.CreateDirectory(avatarRoot);

// Seed Database on startup (Development)
using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
    try
    {
        await seeder.SeedAsync();
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Có lỗi xảy ra khi seed dữ liệu.");
    }
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseCors("AllowFrontend");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// File công khai (avatar, gallery, lịch sử...). Với Local, UseStaticFiles đã phục vụ trước khi tới đây;
// với R2, endpoint này đọc file từ bucket nên URL "/uploads/..." đã lưu trong DB vẫn dùng được.
var uploadContentTypes = new FileExtensionContentTypeProvider();
app.MapGet("/uploads/{**path}", async (string path, IFileStorage storage, HttpContext http, CancellationToken ct) =>
{
    StoredFile? file;
    try { file = await storage.OpenReadAsync("uploads/" + path, ct); }
    catch (InvalidOperationException) { return Results.NotFound(); }
    if (file == null) return Results.NotFound();
    http.Response.Headers.CacheControl = "public, max-age=604800";
    http.Response.Headers["X-Content-Type-Options"] = "nosniff";
    var contentType = uploadContentTypes.TryGetContentType(path, out var type) ? type : file.ContentType ?? "application/octet-stream";
    return Results.Stream(file.Content, contentType);
}).AllowAnonymous();
app.MapHub<MessagingHub>("/hubs/messaging");
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        var result = System.Text.Json.JsonSerializer.Serialize(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new { name = e.Key, status = e.Value.Status.ToString() })
        });
        await context.Response.WriteAsync(result);
    }
});
app.Run();