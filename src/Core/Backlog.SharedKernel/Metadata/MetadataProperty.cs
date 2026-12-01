namespace Backlog.SharedKernel.Metadata;

/// <summary>One field of a <c>meta</c> block as it was written: its key and its
/// values, a scalar being a list of one. <see cref="MetadataReader.ReadProperties"/>
/// reads a block into these, in the block's order.</summary>
/// <param name="Key">The key, lower-cased unless it is an extension key.</param>
/// <param name="Values">The values, never empty.</param>
public sealed record MetadataProperty(string Key, IReadOnlyList<string> Values);
