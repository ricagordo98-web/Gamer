using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Gamer.Api.Features.Auth;
using Gamer.Contracts.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Gamer.Tests.Api;

public sealed class AuthTests : IDisposable
{
    private const string Username = "tester";
    private const string NewPassword = "a-better-password";

    private readonly GamerApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private WebApplicationFactory<Program> CreateHost(string password, IPAddress remote, int maxAttempts = 1000) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Auth:Password", password);
            builder.UseSetting("Auth:MaxAttemptsPerMinute", maxAttempts.ToString());
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new RemoteAddressFilter(remote)));
        });

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new LoginRequest(Username, password));

    [Fact]
    public async Task Login_DefaultPasswordFromAnotherDevice_IsForbidden()
    {
        HttpClient client = CreateHost(AuthOptions.DefaultPassword, IPAddress.Parse("192.168.1.50")).CreateClient();

        HttpResponseMessage login = await LoginAsync(client, AuthOptions.DefaultPassword);
        HttpResponseMessage change = await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest(AuthOptions.DefaultPassword, NewPassword));

        login.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        change.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task Login_DefaultPasswordOnTheSamePc_RequiresChangeAndGivesNoToken(string address)
    {
        HttpClient client = CreateHost(AuthOptions.DefaultPassword, IPAddress.Parse(address)).CreateClient();

        LoginResponse? login = await (await LoginAsync(client, AuthOptions.DefaultPassword)).Content.ReadFromJsonAsync<LoginResponse>();

        login!.MustChangePassword.Should().BeTrue();
        login.Token.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangePassword_FirstLogin_ReturnsWorkingTokenAndReplacesDefault()
    {
        HttpClient client = CreateHost(AuthOptions.DefaultPassword, IPAddress.Loopback).CreateClient();

        HttpResponseMessage change = await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest(AuthOptions.DefaultPassword, NewPassword));
        LoginResponse? session = await change.Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);

        (await client.GetAsync("/api/platforms")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LoginAsync(client, AuthOptions.DefaultPassword)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await LoginAsync(client, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ChangePassword_ExistingSession_IsSignedOut()
    {
        HttpClient client = CreateHost("secret", IPAddress.Loopback).CreateClient();
        LoginResponse? old = await (await LoginAsync(client, "secret")).Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", old!.Token);
        (await client.GetAsync("/api/platforms")).StatusCode.Should().Be(HttpStatusCode.OK);

        await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest("secret", NewPassword));

        (await client.GetAsync("/api/platforms")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangePassword_AfterRestart_IsRemembered()
    {
        await CreateHost("secret", IPAddress.Loopback).CreateClient()
            .PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest("secret", NewPassword));

        HttpClient restarted = CreateHost("secret", IPAddress.Loopback).CreateClient();

        (await LoginAsync(restarted, NewPassword)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LoginAsync(restarted, "secret")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("wrong", NewPassword)]
    [InlineData("secret", "short")]
    [InlineData("secret", "")]
    public async Task ChangePassword_InvalidRequest_ReturnsBadRequestAndKeepsPassword(string current, string next)
    {
        HttpClient client = CreateHost("secret", IPAddress.Loopback).CreateClient();

        HttpResponseMessage change = await client.PutAsJsonAsync("/api/auth/password", new ChangePasswordRequest(current, next));

        change.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await LoginAsync(client, "secret")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Login_TooManyAttempts_IsRejectedEvenWithTheRightPassword()
    {
        HttpClient client = CreateHost("secret", IPAddress.Parse("192.168.1.50"), maxAttempts: 5).CreateClient();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            (await LoginAsync(client, "wrong")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        HttpResponseMessage response = await LoginAsync(client, "secret");

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Demasiadas tentativas");
    }

    private sealed class RemoteAddressFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = address;
                return following(context);
            });
            next(app);
        };
    }
}
