using FWork.API.Extensions;
using FWork.Service.CvService;

// API tự chạy lại chính mình bằng lệnh này để đọc PDF ở một tiến trình riêng.
if (args is [PdfTextExtractor.Command])
{
    await PdfTextExtractor.RunCommandAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApiControllers();
builder.Services.AddSwaggerServices();
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddFrontendCors(builder.Configuration, builder.Environment);
builder.Services.AddRealtime();
builder.Services.AddFWorkAuthentication(builder.Configuration);
builder.Services.AddAuthModule();
builder.Services.AddCandidateProfileModule();
builder.Services.AddNotificationModule();
builder.Services.AddLlmModule(builder.Configuration, builder.Environment);
builder.Services.AddFWorkServices(builder.Configuration, builder.Environment);

await builder.Build().RunFWorkAsync(args);
