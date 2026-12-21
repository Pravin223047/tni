using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
namespace TNI.Blazor.Models.Authentication;
public sealed class ResetPasswordRequest
{
    [Required] public Guid UserId { get; set; }
    [Required, StringLength(4096, MinimumLength = 20)] public string Token { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 8)] public string NewPassword { get; set; } = string.Empty;
    [Required, Compare(nameof(NewPassword)), JsonIgnore] public string ConfirmPassword { get; set; } = string.Empty;
}
