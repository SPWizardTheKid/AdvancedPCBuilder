namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// Login use case: checks a user name and password. Creating the token is the API's job;
/// this class only decides WHO the user is (or that the login failed).
/// </summary>
public sealed class AuthService
{
    private readonly IUserStore _users;
    private readonly IPasswordHasher _passwordHasher;

    public AuthService(IUserStore users, IPasswordHasher passwordHasher)
    {
        _users = users;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// The user, or null when the login fails. Unknown user and wrong password give the SAME result,
    /// so a caller cannot find out which user names exist.
    /// </summary>
    public async Task<AuthenticatedUser?> LoginAsync(
        string userName, string password, CancellationToken cancellationToken = default)
    {
        UserAccount? user = await _users.FindByUserNameAsync(userName, cancellationToken);
        if (user is null)
        {
            // Hash anyway, so an unknown user takes as long as a wrong password (no timing difference).
            _passwordHasher.Hash(password);
            return null;
        }

        if (!_passwordHasher.Verify(password, user.PasswordHash))
        {
            return null;
        }

        return new AuthenticatedUser(user.UserName, user.TenantId, user.Role);
    }
}
