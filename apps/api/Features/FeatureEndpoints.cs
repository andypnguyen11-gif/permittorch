using PermitTorch.Api.Features.Account;
using PermitTorch.Api.Features.Admin;
using PermitTorch.Api.Features.Admin.Removals;
using PermitTorch.Api.Features.Billing;
using PermitTorch.Api.Features.EarlyProjects;
using PermitTorch.Api.Features.EmailDigests;
using PermitTorch.Api.Features.Feedback;
using PermitTorch.Api.Features.LeadOutcomes;
using PermitTorch.Api.Features.Leads;
using PermitTorch.Api.Features.Markets;
using PermitTorch.Api.Features.PreSprinkler;
using PermitTorch.Api.Features.RoofAlerts;
using PermitTorch.Api.Features.RoofLeads;
using PermitTorch.Api.Features.SampleLeads;
using PermitTorch.Api.Features.SocialLeads;
using PermitTorch.Api.Features.SavedLeads;
using PermitTorch.Api.Features.TextAlerts;

namespace PermitTorch.Api.Features;

public static class FeatureEndpoints
{
    /// <summary>Every Features/ slice registers its endpoint group here.
    /// Called once from FeaturesSetup.MapFeatureEndpoints(WebApplication).</summary>
    public static IEndpointRouteBuilder MapFeatureEndpointGroups(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapLeadsEndpoints();
        endpoints.MapLeadOutcomeEndpoints();
        endpoints.MapMarketsEndpoints();
        endpoints.MapSavedLeadsEndpoints();
        endpoints.MapAccountEndpoints();
        endpoints.MapSampleLeadsEndpoints();
        endpoints.MapFeedbackEndpoints();
        endpoints.MapBillingEndpoints();
        endpoints.MapUnsubscribeEndpoints();
        endpoints.MapAdminEndpoints();
        endpoints.MapRemovalEndpoints();
        endpoints.MapPreSprinklerEndpoints();
        endpoints.MapEarlyProjectsEndpoints();
        endpoints.MapRoofLeadsEndpoints();
        endpoints.MapSocialLeadsEndpoints();
        endpoints.MapRoofAlertEndpoints();
        endpoints.MapTextAlertEndpoints();
        endpoints.MapTwilioWebhookEndpoints();
        return endpoints;
    }
}
