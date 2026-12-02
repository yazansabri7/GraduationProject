using Microsoft.AspNetCore.Mvc;

namespace ChatSystem.Tests.Infrastructure;

// Registered ONLY by the test factory: always fails with an unexpected exception
[ApiController]
[Route("__test/boom")]
public class BoomController : ControllerBase
{
    public const string SecretText = "SECRET-TEST-EXCEPTION-DETAILS";

    [HttpGet]
    public IActionResult Get()
    {
        throw new InvalidOperationException(SecretText);
    }
}
