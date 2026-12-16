using Microsoft.AspNetCore.Identity;

namespace MoveStack.Infrastructure;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public ApplicationUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.CreateVersion7().ToString();
    }

    public DateTime CreatedAt { get; set; }
}
