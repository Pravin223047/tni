using System.ComponentModel.DataAnnotations;
namespace TNI.Blazor.Models.Authentication;
public sealed class EmailRequest
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = string.Empty;
}
