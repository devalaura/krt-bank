using KRT.Api.ErrorHandling;
using KRT.Application.Accounts;
using KRT.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Parser messages name .NET types, so invalid JSON gets a generic message instead.
builder.Services.AddControllers()
    .AddJsonOptions(options => options.AllowInputFormatterExceptionMessages = false);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
    options.SwaggerDoc("v1", new() { Title = "KRT Accounts API", Version = "v1" }));
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<CreateAccount>();
builder.Services.AddScoped<GetAccount>();
builder.Services.AddScoped<UpdateAccount>();
builder.Services.AddScoped<DeleteAccount>();

var app = builder.Build();

// Configure the HTTP request pipeline.
app.Services.WarnIfCacheIsDisabled();
app.Services.WarnIfMessagingIsDisabled();

app.UseExceptionHandler();
app.UseStatusCodePages(); // unknown routes and ids also answer with ProblemDetails

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    // Development only: apply pending migrations on startup.
    await app.Services.MigrateDatabaseAsync();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

public partial class Program;
