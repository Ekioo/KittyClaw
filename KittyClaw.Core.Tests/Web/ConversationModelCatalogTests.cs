using System.Net;
using System.Net.Http.Json;
using KittyClaw.Core.Services;
using KittyClaw.Core.Tests.Helpers;
using KittyClaw.Web.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace KittyClaw.Core.Tests.Web;

public sealed class ConversationModelCatalogTests
{
    [Fact]
    public async Task DiscoveryWaitsForStartupAndSharesOneRequestAcrossProjectsAndOpenings()
    {
        using var temp = new TempDir();
        var projects = new ProjectService(temp.Path);
        var firstProject = await projects.CreateProjectAsync("First model project");
        var secondProject = await projects.CreateProjectAsync("Second model project");
        const string endpoint = "http://ollama.example.test:11434";
        await projects.SaveLocalModelConfigAsync(firstProject.Slug, endpoint, null);
        await projects.SaveLocalModelConfigAsync(secondProject.Slug, endpoint + "/", null);

        using var lifetime = new TestLifetime();
        using var handler = new BlockingOllama();
        using var catalog = new ConversationModelCatalog(projects, new TestClients(handler),
            new StartupWorkGate(lifetime), lifetime, NullLogger<ConversationModelCatalog>.Instance);
        var timeout = TimeSpan.FromSeconds(45);

        try
        {
            await catalog.StartAsync(CancellationToken.None).WaitAsync(timeout);
            var firstOpen = catalog.LoadAsync(firstProject.Slug);
            Assert.False(firstOpen.IsCompleted);
            Assert.Equal(0, handler.RequestCount);

            lifetime.MarkStarted();
            await handler.Requested.Task.WaitAsync(timeout);
            var secondOpen = catalog.LoadAsync(secondProject.Slug);
            Assert.False(firstOpen.IsCompleted);
            Assert.False(secondOpen.IsCompleted);
            Assert.Equal(1, handler.RequestCount);

            handler.Release.TrySetResult();
            foreach (var groups in await Task.WhenAll(firstOpen, secondOpen).WaitAsync(timeout))
                Assert.Equal(["test-model-1"], groups.Single(group => group.Label == ModelGroups.OllamaLabel).Models);
            var reopened = await catalog.LoadAsync(firstProject.Slug).WaitAsync(timeout);
            Assert.Equal(["test-model-1"], reopened.Single(group => group.Label == ModelGroups.OllamaLabel).Models);
            Assert.Equal(["test-model-1"], await catalog.GetOllamaModelsAsync(endpoint));
            Assert.Equal(1, handler.RequestCount);

            Assert.Equal(["test-model-2"], await catalog.RefreshOllamaModelsAsync(endpoint));
            var refreshed = await catalog.LoadAsync(secondProject.Slug).WaitAsync(timeout);
            Assert.Equal(["test-model-2"], refreshed.Single(group => group.Label == ModelGroups.OllamaLabel).Models);
            Assert.Equal(2, handler.RequestCount);
        }
        finally
        {
            lifetime.StopApplication();
            using var stopTimeout = new CancellationTokenSource(timeout);
            await catalog.StopAsync(stopTimeout.Token);
        }
    }

    private sealed class TestLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource _started = new();
        private readonly CancellationTokenSource _stopping = new();
        public CancellationToken ApplicationStarted => _started.Token;
        public CancellationToken ApplicationStopping => _stopping.Token;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void MarkStarted() => _started.Cancel();
        public void StopApplication() => _stopping.Cancel();
        public void Dispose()
        {
            _started.Dispose();
            _stopping.Dispose();
        }
    }

    private sealed class TestClients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class BlockingOllama : HttpMessageHandler
    {
        private int _requests;
        public int RequestCount => Volatile.Read(ref _requests);
        public TaskCompletionSource Requested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var requestNumber = Interlocked.Increment(ref _requests);
            Requested.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { models = new[] { new { name = $"test-model-{requestNumber}" } } })
            };
        }
    }
}
