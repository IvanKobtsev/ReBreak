using Microsoft.AspNetCore.Identity;

namespace ReBreak.API.Features.Users;

public sealed class UserService(UserManager<ApplicationUser> userManager)
{
    public Task<ApplicationUser?> FindByIdAsync(string userId) =>
        userManager.FindByIdAsync(userId);
}
