using FluentValidation;
using Inkarr.Features.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Inkarr.Features;

public static class FeaturesServiceCollectionExtensions
{
    public static IServiceCollection AddInkarrFeatures(this IServiceCollection services)
    {
        services.Scan(static scan => scan.FromAssemblyOf<FeaturesMarker>()
            .AddClasses(static c => c.AssignableTo(typeof(IHandler<,>))
                .Where(static t => !t.IsGenericTypeDefinition), publicOnly: false)
            .AsImplementedInterfaces()
            .WithScopedLifetime());

        services.AddValidatorsFromAssemblyContaining<FeaturesMarker>(includeInternalTypes: true);
        services.Decorate(typeof(IHandler<,>), typeof(ValidationDecorator<,>));
        services.Decorate(typeof(IHandler<,>), typeof(LoggingDecorator<,>));

        return services;
    }

    private sealed class FeaturesMarker;
}
