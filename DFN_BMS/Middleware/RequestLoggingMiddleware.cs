using DFN_BMS.DB;
using DFN_BMS.Models;

namespace DFN_BMS.Middleware
{
    public class RequestLoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IServiceScopeFactory _scopeFactory;

        public RequestLoggingMiddleware(
            RequestDelegate next,
            IServiceScopeFactory scopeFactory)
        {
            _next = next;
            _scopeFactory = scopeFactory;
        }

        public async Task Invoke(HttpContext context)
        {
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                db.ErrorLogs.Add(new ErrorLog
                {
                    Message = "API Request Received",
                    Path = context.Request.Path,
                    Method = context.Request.Method,
                    CreatedAt = DateTime.Now
                });

                await db.SaveChangesAsync();
            }

            await _next(context);
        }
    }
}