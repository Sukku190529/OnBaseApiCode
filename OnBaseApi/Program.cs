using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Negotiate; // REQUIRED for Windows SSO / Negotiate scheme
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace OnBaseApi
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // 1. CONFIGURE MULTI-ORIGIN CORS POLICY WITH CREDENTIALS ENABLED
            builder.Services.AddCors(options =>
            {
                options.AddPolicy("CorsPolicy", policy =>
                {
                    policy.WithOrigins(
                                "http://localhost:3000",             // Local dev React app
                                "http://emhub-vstud-01:8080",       // Primary deployment address
                                "http://emhub-vstud-01"             // Naked server domain link
                          )
                          .AllowAnyHeader()
                          .AllowAnyMethod()
                          .AllowCredentials(); // Allows session cookies to pass safely
                });
            });

            var jwtSecret = "YourSuperSecretKeyThatIsAtLeast32CharactersLong!!";
            var key = Encoding.UTF8.GetBytes(jwtSecret);

            // 2. MULTI-SCHEME AUTHENTICATION SETUP (Cookie, JwtBearer, and Negotiate)
            builder.Services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
            })
            .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
            {
                options.Cookie.Name = "OnBase_AuthSession";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
            })
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.RequireHttpsMetadata = false;
                options.SaveToken = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(key),
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ClockSkew = TimeSpan.Zero
                };
            })
            // Registers Negotiate handler to prevent 'No authentication handler is registered for scheme Negotiate' error
            .AddNegotiate(NegotiateDefaults.AuthenticationScheme, options => { });

            builder.Services.AddAuthorization();

            builder.Services.AddControllers()
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.PropertyNamingPolicy = null;
                });

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            var app = builder.Build();

            // SWAGGER CONFIGURATION FOR IIS PRODUCTION
            app.UseSwagger();
            app.UseSwaggerUI(c => {
                c.SwaggerEndpoint("../swagger/v1/swagger.json", "OnBase Financial API v1");
                c.RoutePrefix = "swagger";
            });

            // MIDDLEWARE EXECUTION PIPELINE
            app.UseCors("CorsPolicy");

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            app.Run();
        }
    }
}