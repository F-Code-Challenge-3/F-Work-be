using FWork.API.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
// Module nào cũng có Request và Response lồng nhau nên tên DTO dễ trùng, mà trùng thì Swagger trả lỗi 500.
// Vì vậy dùng tên đầy đủ, và đổi dấu "+" của lớp lồng nhau vì Swagger UI không đọc được.
builder.Services.AddSwaggerGen(options => options.CustomSchemaIds(type => type.ToString().Replace('+', '.')));
builder.Services.AddDatabase(builder.Configuration);
builder.Services.AddFrontendCors(builder.Configuration, builder.Environment);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseAuthorization();
app.MapControllers();

app.Run();
