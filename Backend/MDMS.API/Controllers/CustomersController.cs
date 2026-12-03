using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class CustomersController(ICustomerReadService customerReadService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CustomerDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerDto>>> GetAll(
        [FromQuery] string? zoneId,
        [FromQuery] string? role,
        [FromQuery] string? status,
        [FromQuery] string? q,
        CancellationToken cancellationToken)
    {
        var customers = await customerReadService.GetCustomersAsync(zoneId, role, status, q, cancellationToken);
        return Ok(customers);
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(CustomerDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerDetailsDto>> GetById(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
            return BadRequest("Customer ID is required.");

        var customer = await customerReadService.GetCustomerByIdAsync(id.Trim(), cancellationToken);
        if (customer is null)
            return NotFound(new ProblemDetails
            {
                Title = "Customer not found",
                Detail = $"No customer exists with ID '{id}'."
            });

        return Ok(customer);
    }
}