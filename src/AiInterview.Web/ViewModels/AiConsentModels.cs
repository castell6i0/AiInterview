namespace AiInterview.Web.ViewModels;

public sealed record AiConsentPageModel(string Provider, string? PreviousProvider, string ReturnUrl, bool ProviderChanged = false);
