using CJ.Plug.AIChat.Services;
using CJ.Plug.AIChat.Services.Ingestion;
using CJ.Plug.Models.Abstractions;
using CJ.Plug.Models.Contracts;
using CJ.Plug.Models.Shared;
using Microsoft.Extensions.AI;
using OllamaSharp;


public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAIChatServices(this IServiceCollection services)
    {
        // 对话出站统一收敛到 CJCore ILLMChatService（LLM_* 表为唯一模型真源），
        // 不再硬编码 localhost:11434 / qwen3:4b；本地向量库与 embedding 沿用 Ollama。
        IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator = new OllamaApiClient(new Uri("http://localhost:11434"),
            "all-minilm");

        var vectorStorePath = Path.Combine(AppContext.BaseDirectory, "vector-store.db");
        var vectorStoreConnectionString = $"Data Source={vectorStorePath}";
        services.AddSqliteVectorStore(_ => vectorStoreConnectionString);
        services.AddSqliteCollection<string, IngestedChunk>(IngestedChunk.CollectionName, vectorStoreConnectionString);

        services.AddSingleton<DataIngestor>();
        services.AddSingleton<SemanticSearch>();
        services.AddKeyedSingleton("ingestion_directory", new DirectoryInfo(Path.Combine(GlobalData.MainWebFileServer, "Data")));
        services.AddSingleton<IChatClient, CoreLlmChatClientAdapter>();
        services.AddEmbeddingGenerator(embeddingGenerator);

        return services;
    }

}

