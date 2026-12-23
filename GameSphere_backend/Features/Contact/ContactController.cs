using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Contact;

/// <summary>Messages of the authenticated user to the owner of the site.</summary>
[ApiController]
[Route("api/contact")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class ContactController(ContactService contact) : FeatureController
{
    [HttpPost]
    [AllowDevice]
    [EnableRateLimiting(ContactServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Send(ContactRequest request, CancellationToken cancellationToken) =>
        ToNoContent(await contact.SendAsync(CurrentUserId, request, cancellationToken));
}
