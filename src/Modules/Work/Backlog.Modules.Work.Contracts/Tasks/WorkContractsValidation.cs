using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>
/// Registers the validation metadata of the <c>[ValidatableType]</c> commands this assembly
/// publishes, which the handler pipeline's validation step reads (local ADR 0085 §12).
/// <c>AddTasksModule</c>, <c>AddGoalsModule</c> and <c>AddRoadmapModule</c> each call it.
/// </summary>
public static class WorkContractsValidation
{
    /// <summary>
    /// Adds <c>Microsoft.Extensions.Validation</c> with the metadata the source generator builds
    /// for this assembly's commands.
    /// </summary>
    /// <remarks>
    /// The call has to be made from this assembly: the generator registers the metadata of the
    /// assembly whose code calls <c>AddValidation()</c>, and a command it has none for is passed
    /// with no exception and no log entry.
    /// </remarks>
    public static IServiceCollection AddWorkContractsValidation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddValidation();
    }
}
