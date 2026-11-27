namespace Backlog.UI.Components.Markdown;

/// <summary>The bytes of a picture a host fetched for <see cref="HostedImage"/>, and the image
/// type they are shown as: <c>image/png</c>, <c>image/jpeg</c> or <c>image/webp</c>.</summary>
/// <param name="ContentType">The image type.</param>
/// <param name="Bytes">The picture, as fetched.</param>
public sealed record HostedImageContent(string ContentType, byte[] Bytes);
