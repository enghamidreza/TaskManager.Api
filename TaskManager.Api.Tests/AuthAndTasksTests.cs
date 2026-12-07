using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TaskManager.Api.DTOs;

namespace TaskManager.Api.Tests;

public class AuthAndTasksTests : IClassFixture<CustomWebApplicationFactory>
{
    private const string TestPassword = "Test1234";   // حرف بزرگ + کوچک + رقم
    private readonly CustomWebApplicationFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public AuthAndTasksTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    // کمکی: ثبت‌نام + لاگین و برگرداندن Client با توکن
    private async Task<HttpClient> CreateAuthenticatedClientAsync(string email)
    {
        var client = _factory.CreateClient();

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterDto("تست", email, TestPassword));

        var registerBody = await registerResponse.Content.ReadAsStringAsync();
        Assert.True(registerResponse.IsSuccessStatusCode,
            $"Register failed: {(int)registerResponse.StatusCode} {registerBody}");

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login",
            new LoginDto(email, TestPassword));

        var loginBody = await loginResponse.Content.ReadAsStringAsync();
        Assert.True(loginResponse.IsSuccessStatusCode,
            $"Login failed: {(int)loginResponse.StatusCode} {loginBody}");

        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth!.Token);

        return client;
    }

    [Fact]
    public async Task GetTasks_WithoutToken_Returns401()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/tasks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register",
            new RegisterDto("تست", "wrong@test.com", TestPassword));

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginDto("wrong@test.com", "Bad-password1"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateTask_WithEmptyTitle_Returns400()
    {
        var client = await CreateAuthenticatedClientAsync("empty@test.com");

        var response = await client.PostAsJsonAsync("/api/tasks", new
        {
            title = "",
            priority = "Low"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateTask_Valid_Returns201()
    {
        var client = await CreateAuthenticatedClientAsync("valid@test.com");

        var response = await client.PostAsJsonAsync("/api/tasks", new
        {
            title = "وظیفه تست",
            priority = "High"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task UserB_CannotSee_UserA_Task_Returns404()
    {
        var clientA = await CreateAuthenticatedClientAsync("a@test.com");
        var clientB = await CreateAuthenticatedClientAsync("b@test.com");

        var createResponse = await clientA.PostAsJsonAsync("/api/tasks", new
        {
            title = "وظیفه خصوصی A",
            priority = "Low"
        });
        var created = await createResponse.Content
            .ReadFromJsonAsync<TaskResponseDto>(JsonOptions);
        //var created = await createResponse.Content.ReadFromJsonAsync<TaskResponseDto>();

        var response = await clientB.GetAsync($"/api/tasks/{created!.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}