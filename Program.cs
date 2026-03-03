using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using OrderDispatcher.FileProcessor.Options;
using OrderDispatcher.FileProcessor.Services;
using System.Security.Claims;
using System.Text;
using OrderDispatcher.FileProcessor.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = 50 * 1024 * 1024; // 50 MB
});

builder.WebHost.ConfigureKestrel(o =>
{
    o.Limits.MaxRequestBodySize = 50 * 1024 * 1024; // 50 MB
});

builder.Services.Configure<AwsStorageOptions>(
    builder.Configuration.GetSection(AwsStorageOptions.SectionName));

builder.Services.AddOpenApi();

var jwtSection = builder.Configuration.GetSection("JwtTokenOptions");

var issuer = jwtSection["Issuer"];
var audience = jwtSection["Audience"];
var key = jwtSection["Key"];

if (string.IsNullOrWhiteSpace(issuer) ||
    string.IsNullOrWhiteSpace(audience) ||
    string.IsNullOrWhiteSpace(key))
{
    throw new InvalidOperationException("JwtTokenOptions (Issuer/Audience/Key) is missing in configuration.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key))
        };

        // ✅ Debug: neden 401?
        options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
        {
            OnAuthenticationFailed = ctx =>
            {
                Console.WriteLine("[JWT FAIL] " + ctx.Exception.GetType().Name + " - " + ctx.Exception.Message);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy("OpenCors", policy =>
    {
        policy
            .AllowAnyOrigin()
            .AllowAnyMethod()
            .AllowAnyHeader();
    });
});

builder.Services.AddAuthorization();

builder.Services.AddSingleton<IAmazonS3>(sp =>
{
    var options = sp.GetRequiredService<IOptions<AwsStorageOptions>>().Value;
    if (string.IsNullOrWhiteSpace(options.Region) || string.IsNullOrWhiteSpace(options.BucketName))
        throw new InvalidOperationException("AWS configuration (region/bucket) is missing.");

    var s3Config = new AmazonS3Config
    {
        RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region)
    };

    if (!string.IsNullOrWhiteSpace(options.AccessKeyId) && !string.IsNullOrWhiteSpace(options.SecretAccessKey))
    {
        AWSCredentials credentials = string.IsNullOrWhiteSpace(options.SessionToken)
            ? new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey)
            : new SessionAWSCredentials(options.AccessKeyId, options.SecretAccessKey, options.SessionToken);

        return new AmazonS3Client(credentials, s3Config);
    }

    return new AmazonS3Client(s3Config);
});

builder.Services.AddSingleton<IFileStorageService, S3FileStorageService>();
builder.Services.AddScoped<IFileRecordRepository, FileRecordRepository>();
builder.Services.AddEndpointsApiExplorer();

var app = builder.Build();

// ✅ 1) CORS en üstte (özellikle preflight için)
app.UseCors("OpenCors");

// ✅ 2) Request log auth’tan önce (Authorization header gerçekten geliyor mu?)
app.Use(async (ctx, next) =>
{
    var auth = ctx.Request.Headers.Authorization.ToString();
    Console.WriteLine($"[REQ] {ctx.Request.Method} {ctx.Request.Path} | Auth: {(string.IsNullOrEmpty(auth) ? "<empty>" : auth[..Math.Min(auth.Length, 30)] + "...")}");
    await next();
});

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApi();
app.MapScalarApiReference(options =>
{
    options.Title = "File Upload API";
    options.Theme = ScalarTheme.Mars;
});

app.MapGet("/", () => Results.Redirect("/scalar/v1", permanent: false))
   .ExcludeFromDescription();

app.MapPost("/upload", async (HttpRequest request, IFileStorageService storageService, IFileRecordRepository fileRecordRepository, HttpContext httpContext, CancellationToken cancellationToken) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest("Request must be multipart/form-data.");

    var form = await request.ReadFormAsync(cancellationToken);
    var files = form.Files;

    if (files is null || files.Count == 0)
        return Results.BadRequest("No files were provided.");

    var uploadedPaths = new List<string>(files.Count);

    foreach (var file in files)
    {
        if (file is null || file.Length == 0)
            return Results.BadRequest($"File '{file?.FileName ?? "unknown"}' is empty.");

        var storedPath = await storageService.UploadAsync(file, cancellationToken);
        uploadedPaths.Add(storedPath);
    }

    // ✅ Claim okuma güvenli
    var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
    var createdBy = userId ?? httpContext.User.Identity?.Name ?? "anonymous";

    var imageMasterId = await fileRecordRepository.CreateMasterWithDetailsAsync(
        createdBy, uploadedPaths, cancellationToken);

    return Results.Ok(new { imageMasterId, files = uploadedPaths });
})
.WithName("UploadFile")
.WithDescription("Uploads multiple files to AWS S3 and saves metadata in the database.")
.Accepts<IFormFileCollection>("multipart/form-data")
.Produces(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.WithMetadata(new RequestSizeLimitAttribute(50 * 1024 * 1024))
.WithMetadata(new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 50 * 1024 * 1024 })
.RequireAuthorization()
.DisableAntiforgery();

app.MapGet("/images/{imageMasterId:int}", async (int imageMasterId, IFileRecordRepository fileRecordRepository, CancellationToken cancellationToken) =>
{
    var imageUrls = await fileRecordRepository.GetImageUrlsByMasterIdAsync(imageMasterId, cancellationToken);
    return Results.Ok(imageUrls);
})
.WithName("GetImagesByMasterId")
.WithDescription("Returns image URLs by ImageMasterId.")
.Produces<IReadOnlyList<string>>(StatusCodes.Status200OK)
.RequireAuthorization();

app.MapPost("/images/getByMasterIds", async (ImagesByIdsRequest request, IFileRecordRepository fileRecordRepository, CancellationToken cancellationToken) =>
{
    if (request.masterIds is null || request.masterIds.Count == 0)
    {
        return Results.BadRequest("masterIds is required.");
    }

    var results = await fileRecordRepository.GetImageUrlsByMasterIdsAsync(request.masterIds, cancellationToken);

    var response = results
        .Select(item => new ImageUrlsByItemIdResponse(item.ImageMasterId, item.ImageUrls))
        .ToList();

    return Results.Ok(response);
})
.WithName("GetImagesByMasterIds")
.WithDescription("Returns image URLs for multiple ImageMasterIds.")
.Accepts<ImagesByIdsRequest>("application/json")
.Produces<IReadOnlyList<ImageUrlsByItemIdResponse>>(StatusCodes.Status200OK)
.Produces(StatusCodes.Status400BadRequest)
.RequireAuthorization();

app.Run();
