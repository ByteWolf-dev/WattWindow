using Domain;
using Domain.model;
using Mapster;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Web.Dtos;

namespace Web.Services;

public class AuthService
{
    private readonly WattWindowDbContext _context;
    private readonly IPasswordHasher<User> _passwordHasher;

    private static readonly User DummyUser = new();

    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<User>().HashPassword(
            DummyUser,
            Guid.NewGuid().ToString()));

    public AuthService(
        WattWindowDbContext context,
        IPasswordHasher<User> passwordHasher)
    {
        _context = context;
        _passwordHasher = passwordHasher;
    }

    public async Task<UserDto?> RegisterAsync(
        RegisterDto request,
        CancellationToken cancellationToken = default)
    {
        var username = request.Username.Trim();

        var exists = await _context.Users
            .AnyAsync(
                u => u.Username == username,
                cancellationToken);

        if (exists)
            return null;

        var user = new User
        {
            Username = username,
            CreatedAtUtc = DateTime.UtcNow
        };

        user.PasswordHash = _passwordHasher.HashPassword(
            user,
            request.Password);

        _context.Users.Add(user);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            return null;
        }

        return user.Adapt<UserDto>();
    }

    public async Task<UserDto?> LoginAsync(
        LoginDto request,
        CancellationToken cancellationToken = default)
    {
        var username = request.Username.Trim();

        var user = await _context.Users
            .FirstOrDefaultAsync(
                u => u.Username == username,
                cancellationToken);

        if (user == null)
        {
            // Same hashing work as a real check, so response time doesn't reveal which usernames exist.
            _passwordHasher.VerifyHashedPassword(
                DummyUser,
                DummyHash.Value,
                request.Password);

            return null;
        }

        PasswordVerificationResult result;

        try
        {
            result = _passwordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                request.Password);
        }
        catch (FormatException)
        {
            return null;
        }

        if (result == PasswordVerificationResult.Failed)
            return null;

        if (result ==
            PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = _passwordHasher.HashPassword(
                user,
                request.Password);

            await _context.SaveChangesAsync(cancellationToken);
        }

        return user.Adapt<UserDto>();
    }

    public async Task<UserDto?> GetUserAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(
                u => u.Id == userId,
                cancellationToken);

        return user?.Adapt<UserDto>();
    }
}