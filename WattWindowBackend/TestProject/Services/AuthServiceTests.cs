using Domain;
using Domain.model;
using Microsoft.AspNetCore.Identity;
using TestProject.Helpers;
using Web.Dtos;
using Web.Services;

namespace TestProject.Services;

public class AuthServiceTests : IDisposable
{
    private readonly WattWindowDbContext _context = TestDb.Create();
    private readonly AuthService _service;

    private const string Password = "correct-horse-battery";

    public AuthServiceTests()
    {
        _service = new AuthService(
            _context,
            new PasswordHasher<User>());
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private Task<UserDto?> RegisterAsync(string username)
    {
        return _service.RegisterAsync(new RegisterDto
        {
            Username = username,
            Password = Password
        });
    }

    [Fact]
    public async Task RegisterAsync_CreatesUserWithHashedPassword()
    {
        var result = await RegisterAsync("anna");

        Assert.NotNull(result);
        Assert.Equal("anna", result!.Username);

        var stored = Assert.Single(_context.Users);
        Assert.NotEqual(Password, stored.PasswordHash);
        Assert.False(string.IsNullOrWhiteSpace(stored.PasswordHash));
    }

    [Fact]
    public async Task RegisterAsync_TrimsUsername()
    {
        var result = await RegisterAsync("  anna  ");

        Assert.Equal("anna", result!.Username);
    }

    [Fact]
    public async Task RegisterAsync_WithExistingUsername_ReturnsNull()
    {
        await RegisterAsync("anna");

        var result = await RegisterAsync("anna");

        Assert.Null(result);
        Assert.Single(_context.Users);
    }

    [Fact]
    public async Task LoginAsync_WithCorrectPassword_ReturnsUser()
    {
        var registered = await RegisterAsync("anna");

        var result = await _service.LoginAsync(new LoginDto
        {
            Username = " anna ",
            Password = Password
        });

        Assert.NotNull(result);
        Assert.Equal(registered!.Id, result!.Id);
    }

    [Fact]
    public async Task LoginAsync_WithWrongPassword_ReturnsNull()
    {
        await RegisterAsync("anna");

        var result = await _service.LoginAsync(new LoginDto
        {
            Username = "anna",
            Password = "wrong-password-123"
        });

        Assert.Null(result);
    }

    [Fact]
    public async Task LoginAsync_WithUnknownUser_ReturnsNull()
    {
        var result = await _service.LoginAsync(new LoginDto
        {
            Username = "ghost",
            Password = Password
        });

        Assert.Null(result);
    }

    [Fact]
    public async Task LoginAsync_WithCorruptedHash_ReturnsNull()
    {
        _context.Users.Add(new User
        {
            Username = "broken",
            PasswordHash = "not a valid hash"
        });

        await _context.SaveChangesAsync();

        var result = await _service.LoginAsync(new LoginDto
        {
            Username = "broken",
            Password = Password
        });

        Assert.Null(result);
    }

    [Fact]
    public async Task GetUserAsync_ReturnsRegisteredUser()
    {
        var registered = await RegisterAsync("anna");

        var result = await _service.GetUserAsync(registered!.Id);

        Assert.Equal("anna", result!.Username);
        Assert.Null(await _service.GetUserAsync(12345));
    }
}
