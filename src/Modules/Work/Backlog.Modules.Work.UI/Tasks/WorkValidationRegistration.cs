using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// Registers the validation the Tasks editor's forms run (local ADR 0079). Called from host
/// composition beside <see cref="TasksSurfaceRegistration.AddTasksSurfaces"/>.
/// </summary>
public static class WorkValidationRegistration
{
    /// <summary>
    /// Adds <c>Microsoft.Extensions.Validation</c> with the metadata the source generator
    /// builds for this assembly's <c>[ValidatableType]</c> forms.
    /// </summary>
    /// <remarks>
    /// The call has to be made from this assembly: the generator registers the metadata of
    /// the assembly whose code calls <c>AddValidation()</c>, and a form it has none for is
    /// skipped with no exception and no log entry.
    /// </remarks>
    public static IServiceCollection AddWorkValidation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddValidation();
    }
}
