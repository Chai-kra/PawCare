global using Microsoft.AspNetCore.Authorization;
global using Microsoft.AspNetCore.Mvc;
global using Microsoft.EntityFrameworkCore;
global using System.ComponentModel.DataAnnotations;
global using PawCare;
global using PawCare.Models;

using PawCare.Extensions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddSecretsEnv(builder.Environment.ContentRootPath);   // Secret.env overrides appsettings
builder.Services.AddPawCare(builder.Configuration, builder.Environment);

var app = builder.Build();
app.UsePawCare();
app.Run();