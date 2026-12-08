namespace TaskManager.Api.DTOs;

public record RegisterDto(string FullName, string Email, string Password);

public record LoginDto(string Email, string Password);

public record RefreshRequestDto(string RefreshToken);

public record AuthResponseDto(
    string Token,
    DateTime ExpiresAt,
    string RefreshToken,
    string Email,
    string FullName);