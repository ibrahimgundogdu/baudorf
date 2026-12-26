using Baudorf.Crm.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Baudorf.Crm.Controllers;

/// <summary>Arbeitsbereich baudorf.de: mobile "Mehr"-Seite für alles, was in der Tab-Leiste keinen Platz hat.</summary>
[Authorize(Policy = CrmRollen.PolicyWeb)]
[Route("web")]
public class WebController : CrmController
{
    [HttpGet("mehr")]
    public IActionResult Mehr() => View();
}
