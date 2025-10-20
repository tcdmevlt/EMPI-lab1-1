using System;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;
using Prometheus;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

// реєструємо Prometheus middleware
builder.Services.AddControllers();

var app = builder.Build();

// маршрути для Prometheus
app.UseRouting();
app.UseHttpMetrics(); // <-- цей метод тепер тут

// endpoint з метриками (Prometheus буде брати їх звідси)
app.UseEndpoints(endpoints =>
{
    endpoints.MapMetrics();
});

// Метрики бази даних
var insertCounter = Metrics.CreateCounter("db_inserts_total", "Number of inserts performed");
var updateCounter = Metrics.CreateCounter("db_updates_total", "Number of updates performed");
var selectCounter = Metrics.CreateCounter("db_selects_total", "Number of selects performed");
var lastDuration = Metrics.CreateGauge("db_last_query_duration_ms", "Last query duration in ms");

// Рядок підключення до MySQL (зміниться при запуску через Docker)
string connStr = "Server=mysql;Database=appdb;User=root;Password=rootpass;";

app.MapGet("/", () => "DB metrics generator is running...");

// Окремий потік, який постійно працює з базою
_ = Task.Run(async () =>
{
    await Task.Delay(2000);
    using var conn = new MySqlConnection(connStr);
    await conn.OpenAsync();

    var rnd = new Random();

    while (true)
    {
        var start = DateTime.UtcNow;
        string op = rnd.Next(3) switch
        {
            0 => "insert",
            1 => "update",
            _ => "select"
        };

        using var cmd = conn.CreateCommand();
        if (op == "insert")
        {
            cmd.CommandText = "INSERT INTO items (name, value) VALUES (@n, @v)";
            cmd.Parameters.AddWithValue("@n", "item_" + rnd.Next(1000));
            cmd.Parameters.AddWithValue("@v", rnd.Next(100));
            await cmd.ExecuteNonQueryAsync();
            insertCounter.Inc();
        }
        else if (op == "update")
        {
            cmd.CommandText = "UPDATE items SET value = value + 1 WHERE id = (SELECT id FROM items ORDER BY RAND() LIMIT 1)";
            await cmd.ExecuteNonQueryAsync();
            updateCounter.Inc();
        }
        else
        {
            cmd.CommandText = "SELECT COUNT(*) FROM items";
            await cmd.ExecuteScalarAsync();
            selectCounter.Inc();
        }

        var duration = (DateTime.UtcNow - start).TotalMilliseconds;
        lastDuration.Set(duration);

        await Task.Delay(2000);
    }
});

app.Run("http://0.0.0.0:5000");
