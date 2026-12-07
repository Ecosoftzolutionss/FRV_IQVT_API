
using DFN_BMS.DB;
using Microsoft.EntityFrameworkCore;

namespace DFN_BMS.Middleware
{
    public class SessionMiddleware
    {
        private readonly RequestDelegate _next;

        public SessionMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task Invoke(HttpContext context, AppDbContext db)
        {
            var path = context.Request.Path.Value?.ToLower() ?? "";

            // Allow only public endpoints
            if (context.Request.Method == HttpMethods.Options ||
                context.Request.Path.StartsWithSegments("/api/auth/login") &&
                context.Request.Path.Value?.Equals(
                    "/api/auth/login",
                    StringComparison.OrdinalIgnoreCase) == true ||
                context.Request.Path.StartsWithSegments("/swagger") ||
                context.Request.Path.StartsWithSegments("/favicon"))
            {
                await _next(context);
                return;
            }

            // Validate session for all other API endpoints
            var sessionId = context.Request.Headers["SessionId"].FirstOrDefault();

            if (string.IsNullOrWhiteSpace(sessionId))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsync("Unauthorized");
                return;
            }

            var user = await db.UserMasters.FirstOrDefaultAsync(x =>
                x.SessionId != null &&
                x.SessionId.ToString() == sessionId &&
                x.IsLoggedIn);

            if (user == null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsync("Session Expired");
                return;
            }

            // Validate last activity safely
            if (!user.LastActivity.HasValue)
            {
                user.IsLoggedIn = false;
                user.SessionId = null;
                user.DeviceId = null;
                user.LoginTime = null;
                user.LastActivity = null;

                await db.SaveChangesAsync();

                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsync("Session Expired");
                return;
            }

            var elapsed = DateTime.Now
                .Subtract(user.LastActivity.Value).TotalMinutes;

            if (elapsed >= 10)
            {
                user.IsLoggedIn = false;
                user.SessionId = null;
                user.DeviceId = null;
                user.LoginTime = null;
                user.LastActivity = null;

                await db.SaveChangesAsync();

                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsync("Session Expired");
                return;
            }

            await _next(context);
        }
    }
}
