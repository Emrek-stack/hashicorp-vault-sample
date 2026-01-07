using Company.VaultClient;
using Company.VaultClient.Health;
using Sample.WebApi.BackgroundServices;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCompanyVaultClient(builder.Configuration);
builder.Services.AddHealthChecks().AddCheck<VaultHealthCheck>("vault");
builder.Services.Configure<Sample.WebApi.Controllers.DatabaseOptions>(builder.Configuration.GetSection("Database"));

builder.Services.AddHostedService<VaultTokenRenewalService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
