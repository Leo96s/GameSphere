using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GameSphere_backend.Features.Medals;

[ApiController]
[Route("api/library/medals")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class MedalsController(MedalService medals) : FeatureController
{
    [HttpGet]
    [AllowDevice]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await medals.ListAsync(CurrentUserId, cancellationToken));
}
