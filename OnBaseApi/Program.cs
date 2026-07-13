using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Negotiate;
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
                                "http://localhost:3000",             // For your local testing environment
                                "http://emhub-vstud-01:8080",       // Your primary frontend web deployment address
                                "http://emhub-vstud-01"             // Naked server domain link fallback
                          )
                          .AllowAnyHeader()
                          .AllowAnyMethod()
                          .AllowCredentials(); // CRITICAL: Tells the browser it is safe to pass the Windows SSO Token
                });
            });

            var jwtSecret = "YourSuperSecretKeyThatIsAtLeast32CharactersLong!!";
            var key = Encoding.UTF8.GetBytes(jwtSecret);

            // 2. MIXED MODE AUTHENTICATION (Defaulting to JWT, Fallback to Negotiate)
            builder.Services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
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
            // Explicitly register Negotiate for your Windows SSO Login endpoint
            .AddNegotiate(NegotiateDefaults.AuthenticationScheme, options => { });

            builder.Services.AddAuthorization();

            // Enforces loose camelCase casing evaluation across incoming payloads
            builder.Services.AddControllers()
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
                });

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();

            var app = builder.Build();

            // ===================================================================
            // FIXED FOR IIS PRODUCTION: Removed environment lock and added relative path tracking
            // ===================================================================
            app.UseSwagger();
            app.UseSwaggerUI(c => {
                // FIXED PATH: Points cleanly back one level so the IIS nested '/api' sub-app finds the definition document
                c.SwaggerEndpoint("../swagger/v1/swagger.json", "OnBase Financial API v1");
                c.RoutePrefix = "swagger";
            });

            // 3. MIDDLEWARE EXECUTION PIPELINE ORDER (CRITICAL)
            app.UseCors("CorsPolicy");

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();

            app.Run();
        }
    }
}