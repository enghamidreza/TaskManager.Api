using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskManager.Api.Data;
using TaskManager.Api.DTOs;
using TaskManager.Api.Models;
using TaskManager.Api.Services;

namespace TaskManager.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    //مسئول ساخت یوزر و هش کرده پسورد :UserManager
    private readonly UserManager<AppUser> _userManager;
    private readonly ITokenService _tokenService;
    private readonly AppDbContext _context;
    private readonly IConfiguration _config;

    public AuthController(UserManager<AppUser> userManager, ITokenService tokenService,
        AppDbContext context, IConfiguration config)
    {
        _userManager = userManager;
        _tokenService = tokenService;
        _context = context;
        _config = config;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterDto dto)
    {
        var existing = await _userManager.FindByEmailAsync(dto.Email);
        if (existing is not null)
            return BadRequest("این ایمیل قبلاً ثبت شده است.");

        var user = new AppUser
        {
            UserName = dto.Email,
            Email = dto.Email,
            FullName = dto.FullName
        };

        var result = await _userManager.CreateAsync(user, dto.Password);

        if (!result.Succeeded)
            return BadRequest(result.Errors.Select(e => e.Description));

        return Ok(new { message = "ثبت‌نام با موفقیت انجام شد." });
    }
    private async Task<AuthResponseDto> IssueTokensAsync(AppUser user)
    {
        var (accessToken, expiresAt) = _tokenService.CreateToken(user);

        var refreshToken = _tokenService.GenerateRefreshToken();
        var days = int.Parse(_config["Jwt:RefreshTokenDays"] ?? "7");

        _context.RefreshTokens.Add(new RefreshToken
        {
            TokenHash = _tokenService.HashToken(refreshToken),
            ExpiresAt = DateTime.UtcNow.AddDays(days),
            UserId = user.Id
        });
        await _context.SaveChangesAsync();

        return new AuthResponseDto(accessToken, expiresAt, refreshToken,
            user.Email!, user.FullName);
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponseDto>> Login(LoginDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);

        if (user is null || !await _userManager.CheckPasswordAsync(user, dto.Password))
            return Unauthorized("ایمیل یا رمز عبور اشتباه است.");

        return Ok(await IssueTokensAsync(user));
    }
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponseDto>> Refresh(RefreshRequestDto dto)
    {
        var hash = _tokenService.HashToken(dto.RefreshToken);

        var stored = await _context.RefreshTokens
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.TokenHash == hash);

        if (stored is null)
            return Unauthorized("توکن نامعتبر است.");

        // استفاده دوباره از توکن باطل‌شده: احتمال سرقت، همه توکن‌های کاربر را باطل کن
        //«R1 را فقط یک نفر باید داشته باشد و قبلاً مصرفش کرده است. حالا یک نفر دیگر دارد همان را می‌فرستد. یعنی دو نسخه از آن وجود دارد، احتمالاً یکی دزد است.»
        if (stored.RevokedAt is not null)
        {
            await RevokeAllAsync(stored.UserId);
            return Unauthorized("توکن نامعتبر است.");
        }

        if (stored.ExpiresAt <= DateTime.UtcNow)
            return Unauthorized("توکن منقضی شده است.");

        stored.RevokedAt = DateTime.UtcNow;   // Rotation: توکن قدیمی باطل
        await _context.SaveChangesAsync();

        return Ok(await IssueTokensAsync(stored.User!));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequestDto dto)
    {
        var hash = _tokenService.HashToken(dto.RefreshToken);

        var stored = await _context.RefreshTokens
            .FirstOrDefaultAsync(r => r.TokenHash == hash && r.RevokedAt == null);

        if (stored is not null)
        {
            stored.RevokedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        return NoContent();
    }
    //اگر کاربر از چند دستگاه مختلف وارد حسابش شده باشد، با اجرای این متد، تمام نشست‌های فعال او باطل می‌شوند
    private async Task RevokeAllAsync(string userId)
    {
        await _context.RefreshTokens
            .Where(r => r.UserId == userId && r.RevokedAt == null)
            //ExecuteUpdateAsync :اپدیت در دیتابیس 
            // SetProperty : مقدار بده 
            //DateTime.UtcNow اپدیت اش کن به  RevokedAt این متغیر     
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, DateTime.UtcNow));
    }
}