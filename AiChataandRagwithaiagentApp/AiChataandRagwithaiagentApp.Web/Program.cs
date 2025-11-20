using AiChataandRagwithaiagentApp.Web.Components;
using AiChataandRagwithaiagentApp.Web.Services;
using AiChataandRagwithaiagentApp.Web.Services.Ingestion;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;
using Microsoft.Extensions.AI;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

builder.AddOllamaApiClient("chat")
    .AddChatClient()
    .UseFunctionInvocation()
    .UseOpenTelemetry(configure: c =>
        c.EnableSensitiveData = builder.Environment.IsDevelopment());

// Register the AI Agent using the Agent Framework
//builder.AddAIAgent("ChatAgent", (sp, key) =>
//{
//    // Get required services
//    var logger = sp.GetRequiredService<ILogger<Program>>();
//    logger.LogInformation("Configuring AI Agent with key '{Key}' for model '{Model}'", key, "gpt-4o-mini");

//    var searchFunctions = sp.GetRequiredService<SearchFunctions>();
//    var weatherFunctions = sp.GetRequiredService<WeatherFunctions>();
//    var chatClient = sp.GetRequiredService<IChatClient>();

//    // Create and configure the AI agent
//    var aiAgent = chatClient.CreateAIAgent(
//        name: key,
//        instructions: "You can search documents and check weather.",
//        description: "You can search documents and check weather.",
//        tools: [AIFunctionFactory.Create(searchFunctions.SearchAsync), 
//            AIFunctionFactory.Create(weatherFunctions.GetWeatherAsync)]
//        )
//    .AsBuilder()
//    .UseOpenTelemetry(configure: c =>
//        c.EnableSensitiveData = builder.Environment.IsDevelopment())
//    .Build();

//    return aiAgent;
//});

builder.AddAIAgent("ResearchAgent", (sp, key) =>
{
    var chatClient = sp.GetRequiredService<IChatClient>();
    var searchFunctions = sp.GetRequiredService<SearchFunctions>();

    return chatClient.CreateAIAgent(
        name: "ResearchAgent",
        instructions: "You are a research specialist. Find and summarize information from documents.",
        tools: [AIFunctionFactory.Create(searchFunctions.SearchAsync)]
    ).AsBuilder().Build();
});

// Register a writing agent
builder.AddAIAgent("WritingAgent", (sp, key) =>
{
    var chatClient = sp.GetRequiredService<IChatClient>();

    return chatClient.CreateAIAgent(
        name: "WritingAgent",
        instructions: "You are a writing specialist. Take information and create well-structured, engaging content.",
        tools: []
    ).AsBuilder().Build();
});

// Register a coordinator agent that uses both
builder.AddAIAgent("CoordinatorAgent", (sp, key) =>
{
    var chatClient = sp.GetRequiredService<IChatClient>();
    var researchAgent = sp.GetRequiredKeyedService<AIAgent>("ResearchAgent");
    var writingAgent = sp.GetRequiredKeyedService<AIAgent>("WritingAgent");

    // Create functions that delegate to other agents
    async Task<string> ResearchAsync(string topic)
    {
        var messages = new[] { new ChatMessage(ChatRole.User, topic) };
        var result = await researchAgent.RunAsync(messages);
        return result.Text ?? "";
    }

    async Task<string> WriteAsync(string content)
    {
        var messages = new[] { new ChatMessage(ChatRole.User, $"Write an article based on: {content}") };
        var result = await writingAgent.RunAsync(messages);
        return result.Text ?? "";
    }

    return chatClient.CreateAIAgent(
        name: "CoordinatorAgent",
        instructions: "Coordinate research and writing to create comprehensive articles.",
        tools: [
            AIFunctionFactory.Create(ResearchAsync),
            AIFunctionFactory.Create(WriteAsync)
        ]
    ).AsBuilder().Build();
});


builder.AddOllamaApiClient("embeddings")
    .AddEmbeddingGenerator();

builder.AddQdrantClient("vectordb");
builder.Services.AddQdrantVectorStore();
builder.Services.AddQdrantCollection<Guid, IngestedChunk>(IngestedChunk.CollectionName);
builder.Services.AddSingleton<DataIngestor>();
builder.Services.AddSingleton<SemanticSearch>();
builder.Services.AddKeyedSingleton("ingestion_directory", new DirectoryInfo(Path.Combine(builder.Environment.WebRootPath, "Data")));
// Applies robust HTTP resilience settings for all HttpClients in the Web project,
// not across the entire solution. It's aimed at supporting Ollama scenarios due
// to its self-hosted nature and potentially slow responses.
// Remove this if you want to use the global or a different HTTP resilience policy instead.
builder.Services.AddOllamaResilienceHandler();
builder.Services.AddTransient<SearchFunctions>();
builder.Services.AddTransient<WeatherFunctions>();
var app = builder.Build();

app.MapDefaultEndpoints();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();

app.UseStaticFiles();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
