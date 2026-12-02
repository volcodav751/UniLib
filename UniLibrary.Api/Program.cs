using Npgsql;
using Microsoft.AspNetCore.StaticFiles;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using UniLibrary.Api.Data;
using UniLibrary.Api.Repos;
using UniLibrary.Api.Services;
using UniLibrary.Api.Services.Auth;
using UniLibrary.Api.Services.Books;
using UniLibrary.Api.Services.Common;
using UniLibrary.Api.Services.Files;
using UniLibrary.Api.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddHttpContextAccessor();

string connectionString = builder.Configuration.GetConnectionString("UniLib")
    ?? throw new InvalidOperationException("Configure ConnectionStrings__UniLib for PostgreSQL.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddScoped<PgSession>();

builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<PdfPreviewService>();

builder.Services.AddScoped<IBookRepository, BookRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IBookFileRepository, BookFileRepository>();

builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IBookService, BookService>();
builder.Services.AddScoped<IBookFileService, BookFileService>();

string jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Configure Jwt__Key (at least 32 bytes).");

byte[] jwtKeyBytes = Encoding.UTF8.GetBytes(jwtKey);
if (jwtKeyBytes.Length < 32) throw new InvalidOperationException("Jwt__Key must contain at least 32 bytes.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(jwtKeyBytes),
            ClockSkew = TimeSpan.FromMinutes(2)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                string? accessToken = context.Request.Query["access_token"];
                PathString path = context.HttpContext.Request.Path;

                if (!string.IsNullOrWhiteSpace(accessToken) && path.StartsWithSegments("/api/books"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddPolicy("BlazorCors", policy =>
    {
        policy
            .WithOrigins("https://localhost:7170")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

var types = new FileExtensionContentTypeProvider();
types.Mappings[".wasm"] = "application/wasm";
foreach (var extension in new[] { ".dat", ".blat", ".dll", ".webcil", ".pdb" })
    types.Mappings[extension] = "application/octet-stream";
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = types });
app.UseCors("BlazorCors");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", (PgSession db) =>
    db.Scalar("SELECT to_regclass('public.book_catalog')::text") is string
        ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));
app.MapFallbackToFile("index.html");

app.Run();
