using AcademicLiteratureAssistant.Data;
using AcademicLiteratureAssistant.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// 註冊 MVC 服務
builder.Services.AddControllersWithViews();

// 註冊 EF Core 與 LocalDB 連線
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// 在 var app = builder.Build(); 之前加入：
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60); // 閒置 60 分鐘過期
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// 註冊 PDF 擷取服務
builder.Services.AddScoped<PdfService>();

// 註冊 Ollama HttpClient（地端 7B 模型推論可能較久，將 Timeout 設為 3 分鐘）
builder.Services.AddHttpClient<OllamaService>((sp, client) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var baseUrl = config["Ollama:BaseUrl"] ?? "http://localhost:11434";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromMinutes(10);
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseSession(); // 務必加在 UseRouting() 之後、MapControllerRoute() 之前
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
