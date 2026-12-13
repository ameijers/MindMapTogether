namespace MindMapTogether.Api.Contracts;

/// <summary>What the web app must know before somebody can sign in. Anybody can read this.</summary>
/// <param name="ClientId">The app registration of the web app, not the one of the API.</param>
public sealed record ConfigResponse(string Authority, string ClientId, string Scope);
