using Microsoft.AspNetCore.Identity;

namespace TNI.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>

{

    public string EmployeeId { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public bool IsCompanyEmailVerified { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

}
 