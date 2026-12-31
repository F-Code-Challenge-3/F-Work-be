using FWork.API.Extensions;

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
builder.Services.AddFWorkServices();

await builder.Build().RunFWorkAsync(args);
