using Architecture.Core.Rag;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Architecture.McpServer;

/// <summary>
/// Persists Ollama embeddings as SQLite TEXT containing JSON; similarity is ranked in C#.
/// Requires localhost:11434 and nomic-embed-text. Missing, changed-content, or changed-model
/// embeddings are rebuilt on search. Returns up to 10 candidates without a relevance cutoff.
/// Reindex after replacing model weights under the same model name by clearing EmbeddingJson.
/// </summary>
public sealed class SemanticPatternSearch : IDisposable
{
    private readonly IDbContextFactory<ArchitectureDbContext> _contextFactory;
    private readonly OllamaEmbeddingClient _embeddings;
    private readonly SemaphoreSlim _indexLock = new(1, 1);

    public SemanticPatternSearch(
        IDbContextFactory<ArchitectureDbContext> contextFactory,
        OllamaEmbeddingClient embeddings)
    {
        _contextFactory = contextFactory;
        _embeddings = embeddings;
    }

    public async Task<IReadOnlyList<PatternMatch>> SearchAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        await _indexLock.WaitAsync(cancellationToken);
        try
        {
            await using var db = await _contextFactory.CreateDbContextAsync(
                cancellationToken);
            var patterns = await db.Patterns.OrderBy(p => p.Id)
                .ToListAsync(cancellationToken);

            if (patterns.Count == 0)
            {
                return Array.Empty<PatternMatch>();
            }

            var queryVector = await _embeddings.EmbedAsync(
                query, isQuery: true, cancellationToken);
            var matches = new List<PatternMatch>();

            foreach (var pattern in patterns)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var text = JsonSerializer.Serialize(new
                {
                    pattern.Name,
                    pattern.Description,
                    pattern.Benefits,
                    pattern.Tradeoffs
                });
                var hash = Convert.ToHexString(SHA256.HashData(
                    Encoding.UTF8.GetBytes(text)));

                float[] vector;
                if (pattern.EmbeddingJson is null ||
                    pattern.EmbeddingModel != _embeddings.Model ||
                    pattern.EmbeddingContentHash != hash)
                {
                    vector = await _embeddings.EmbedAsync(
                        text, isQuery: false, cancellationToken);
                    pattern.EmbeddingJson = JsonSerializer.Serialize(vector);
                    pattern.EmbeddingModel = _embeddings.Model;
                    pattern.EmbeddingContentHash = hash;
                }
                else
                {
                    vector = JsonSerializer.Deserialize<float[]>(
                        pattern.EmbeddingJson)
                        ?? throw new InvalidDataException(
                            $"Pattern {pattern.Id} has a null stored embedding.");
                }

                matches.Add(new PatternMatch(
                    pattern.Id, pattern.Name, pattern.Description,
                    CosineSimilarity(queryVector, vector)));
            }

            await db.SaveChangesAsync(cancellationToken);
            return matches.OrderByDescending(match => match.Similarity)
                .ThenBy(match => match.Id).Take(10).ToList();
        }
        finally
        {
            _indexLock.Release();
        }
    }

    private static double CosineSimilarity(float[] left, float[] right)
    {
        if (left.Length == 0 || left.Length != right.Length)
        {
            throw new InvalidDataException(
                "Embedding dimensions do not match. Clear stored embeddings and reindex.");
        }

        double dot = 0, leftNorm = 0, rightNorm = 0;
        for (var i = 0; i < left.Length; i++)
        {
            if (!float.IsFinite(left[i]) || !float.IsFinite(right[i]))
            {
                throw new InvalidDataException("An embedding contains a non-finite value.");
            }

            dot += (double)left[i] * right[i];
            leftNorm += (double)left[i] * left[i];
            rightNorm += (double)right[i] * right[i];
        }

        if (leftNorm == 0 || rightNorm == 0)
        {
            throw new InvalidDataException("An embedding has zero magnitude.");
        }

        return Math.Clamp(dot / Math.Sqrt(leftNorm * rightNorm), -1, 1);
    }

    public void Dispose() => _indexLock.Dispose();
}

public sealed record PatternMatch(
    int Id, string Name, string Description, double Similarity);
