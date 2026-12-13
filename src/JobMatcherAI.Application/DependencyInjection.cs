using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace JobMatcherAI.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(assembly));
        services.AddScoped<IValidator<Features.CvIngestion.UploadAndAnalyzeCvCommand>,
            Features.CvIngestion.UploadAndAnalyzeCvCommandValidator>();

        return services;
    }
}
