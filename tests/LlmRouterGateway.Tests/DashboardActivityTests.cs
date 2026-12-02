using LlmRouterGateway.Api.Dashboard;
using LlmRouterGateway.Domain;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.VisualStudio.TestPlatform.TestHost;
using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace LlmRouterGateway.Tests;

public sealed class DashboardActivityTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public DashboardActivityTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Add_ShouldKeepNewestFirst_TruncateLongPrompt_AndEnforceMaxEntries()
    {
        var store = new DashboardActivityStore();
        var longPrompt = new string('a', 120);

        for (var i = 1; i <= 35; i++)
        {
            var prompt = i == 35 ? longPrompt : $"prompt-{i}";
            var req = new ChatRequest(
                TenantId: $"tenant-{i}",
                Prompt: prompt,
                Model: "fast-mini");

            store.Add(req, new { isSuccess = true }, elapsedMs: i * 10);
        }

        var recent = store.GetRecent();

        Assert.Equal(30, recent.Count);
        Assert.Equal("tenant-35", recent[0].TenantId);
        Assert.EndsWith("...", recent[0].PromptPreview);
        Assert.Equal(83, recent[0].PromptPreview.Length);
        Assert.Equal("tenant-6", recent[^1].TenantId);
    }

    [Fact]
    public async Task GetActivity_ShouldReturnOkAndList()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/v1/activity");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await response.Content.ReadFromJsonAsync<List<DashboardActivityStore.ActivityEntry>>();
        Assert.NotNull(items);
    }

    [Fact]
    public async Task ResetCircuit_ShouldReturnOk()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsync("/v1/circuits/balanced-pro/reset", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}