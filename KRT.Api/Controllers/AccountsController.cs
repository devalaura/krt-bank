using KRT.Application.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace KRT.Api.Controllers;

[ApiController]
[Route("accounts")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
public class AccountsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<AccountResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        CreateAccountRequest request, [FromServices] CreateAccount createAccount, CancellationToken ct)
    {
        var response = await createAccount.ExecuteAsync(request, ct);

        return CreatedAtAction(nameof(Get), new { id = response.Id }, response);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<AccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, [FromServices] GetAccount getAccount, CancellationToken ct)
    {
        return Ok(await getAccount.ExecuteAsync(id, ct));
    }

    [HttpPatch("{id:guid}")]
    [ProducesResponseType<AccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id, UpdateAccountRequest request, [FromServices] UpdateAccount updateAccount, CancellationToken ct)
    {
        return Ok(await updateAccount.ExecuteAsync(id, request, ct));
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id, [FromServices] DeleteAccount deleteAccount, CancellationToken ct)
    {
        await deleteAccount.ExecuteAsync(id, ct);

        return NoContent();
    }
}
