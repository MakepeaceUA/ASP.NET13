using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;
using CinemaBookingApi.Database;
using CinemaBookingApi.Dtos;
using CinemaBookingApi.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<CinemaDbContext>(options =>
    options.UseInMemoryDatabase("CinemaDb"));

const string JwtKey = "123456SuperSecretKeyForJWTAuthorization78910!";
const string JwtIssuer = "CinemaApiIssuer";
const string JwtAudience = "CinemaApiAudience";

builder.Services.AddAuthentication(options =>
{

    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
})
.AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
{
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
})
.AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = JwtIssuer,
        ValidAudience = JwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtKey))
    };
});

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CinemaDbContext>();
    if (!db.MovieShows.Any())
    {
        db.MovieShows.AddRange(
            new MovieShow { Id = 1, Title = "Title01", StartTime = DateTime.Now.AddHours(3), Duration = 169, AvailableSeats = 50 },
            new MovieShow { Id = 2, Title = "Title02", StartTime = DateTime.Now.AddHours(5), Duration = 148, AvailableSeats = 40 },
            new MovieShow { Id = 3, Title = "Title03", StartTime = DateTime.Now.AddHours(8), Duration = 166, AvailableSeats = 60 }
        );
        db.SaveChanges();
    }
}


app.MapGet("/movies", async (CinemaDbContext db) => 
    await db.MovieShows.ToListAsync());

app.MapGet("/movies/{id:int}", async (int id, CinemaDbContext db) =>
{
    var show = await db.MovieShows.FindAsync(id);
    return show is not null ? Results.Ok(show) : Results.NotFound("Сеанс не найден.");
});

app.MapPost("/auth/register", async (RegisterDto dto, CinemaDbContext db) =>
{
    if (await db.Users.AnyAsync(u => u.Email == dto.Email))
        return Results.BadRequest("Пользователь с таким Email уже существует.");

    var user = new User
    {
        Email = dto.Email,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
        Name = dto.Name
    };

    db.Users.Add(user);
    await db.SaveChangesAsync();

    return Results.Ok("Регистрация успешна.");
});

app.MapPost("/auth/login", async (LoginDto dto, CinemaDbContext db, HttpContext context) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Email == dto.Email);
    if (user is null || !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
        return Results.Json(new { message = "Неверный логин или пароль" }, statusCode: StatusCodes.Status401Unauthorized);

    var claims = new[]
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Email, user.Email),
        new Claim(ClaimTypes.Name, user.Name)
    };

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);

    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

    return Results.Ok(new { message = "Вход выполнен успешно", user = user.Name });
});

app.MapPost("/auth/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok("Выход выполнен успешно.");
});

app.MapGet("/bookings", async (CinemaDbContext db, ClaimsPrincipal principal) =>
{
    var userIdStr = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!int.TryParse(userIdStr, out int userId))
        return Results.Unauthorized();

    var userBookings = await db.Bookings.Where(b => b.UserId == userId).ToListAsync();
    return Results.Ok(userBookings);
})
.RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme });

app.MapPost("/bookings/create", async (BookingCreateDto dto, CinemaDbContext db, ClaimsPrincipal principal) =>
{
    var userIdStr = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!int.TryParse(userIdStr, out int userId))
        return Results.Unauthorized();

    var movie = await db.MovieShows.FindAsync(dto.MovieShowId);
    if (movie is null)
        return Results.NotFound("Сеанс не найден.");

    if (movie.AvailableSeats < dto.NumberOfSeats)
        return Results.BadRequest("Недостаточно свободных мест.");

    movie.AvailableSeats -= dto.NumberOfSeats;

    var booking = new Booking
    {
        UserId = userId,
        MovieShowId = dto.MovieShowId,
        NumberOfSeats = dto.NumberOfSeats,
        BookingTime = DateTime.UtcNow
    };

    db.Bookings.Add(booking);
    await db.SaveChangesAsync();

    return Results.Ok(booking);
})
.RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme });


app.MapPost("/jwt/register", async (RegisterDto dto, CinemaDbContext db) =>
{
    if (await db.Users.AnyAsync(u => u.Email == dto.Email))
        return Results.BadRequest("Пользователь с таким Email уже существует.");

    var user = new User
    {
        Email = dto.Email,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
        Name = dto.Name
    };

    db.Users.Add(user);
    await db.SaveChangesAsync();

    return Results.Ok("Регистрация успешна.");
});

app.MapPost("/jwt/login", async (LoginDto dto, CinemaDbContext db) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Email == dto.Email);
    if (user is null || !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
        return Results.Json(new { message = "Неверный логин или пароль" }, statusCode: StatusCodes.Status401Unauthorized);

    var claims = new[]
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Email, user.Email),
        new Claim(ClaimTypes.Name, user.Name)
    };

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtKey));
    var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: JwtIssuer,
        audience: JwtAudience,
        claims: claims,
        expires: DateTime.UtcNow.AddHours(2),
        signingCredentials: creds
    );

    var tokenString = new JwtSecurityTokenHandler().WriteToken(token);

    return Results.Ok(new TokenResponseDto(tokenString, user.Email));
});

app.MapGet("/jwt/bookings", async (CinemaDbContext db, ClaimsPrincipal principal) =>
{
    var userIdStr = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!int.TryParse(userIdStr, out int userId))
        return Results.Unauthorized();

    var userBookings = await db.Bookings.Where(b => b.UserId == userId).ToListAsync();
    return Results.Ok(userBookings);
})
.RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme });

app.MapPost("/jwt/bookings/create", async (BookingCreateDto dto, CinemaDbContext db, ClaimsPrincipal principal) =>
{
    var userIdStr = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!int.TryParse(userIdStr, out int userId))
        return Results.Unauthorized();

    var movie = await db.MovieShows.FindAsync(dto.MovieShowId);
    if (movie is null)
        return Results.NotFound("Сеанс не найден.");

    if (movie.AvailableSeats < dto.NumberOfSeats)
        return Results.BadRequest("Недостаточно свободных мест.");

    movie.AvailableSeats -= dto.NumberOfSeats;

    var booking = new Booking
    {
        UserId = userId,
        MovieShowId = dto.MovieShowId,
        NumberOfSeats = dto.NumberOfSeats,
        BookingTime = DateTime.UtcNow
    };

    db.Bookings.Add(booking);
    await db.SaveChangesAsync();

    return Results.Ok(booking);
})
.RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme });

app.Run();
