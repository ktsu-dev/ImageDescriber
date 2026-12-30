// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.ImageDescriber;

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using ktsu.Semantics.Paths;
using ktsu.Semantics.Strings;

/// <summary>
/// Reads the known paths of an imported export, which may come from a machine on another operating system.
/// </summary>
/// <remarks>
/// The store is keyed by content hash, so an entry's description is still worth having when its paths
/// name locations on another machine. A path that is absolute on another operating system but not on
/// this one, such as <c>C:\Users\me\a.jpg</c> read on Linux or <c>/home/me/a.jpg</c> read on Windows,
/// is dropped so that the entry can still be merged. Any other path that is not absolute here, such as
/// a relative one, still fails the import.
/// </remarks>
internal static partial class ForeignPaths
{
	/// <summary>
	/// Converts one known path, or reports that it is absolute only on another operating system.
	/// </summary>
	/// <param name="path">The path as written in the export.</param>
	/// <param name="converted">The path, when it is absolute on this operating system.</param>
	/// <returns><see langword="true"/> when the path converted; <see langword="false"/> when it is absolute
	/// only on another operating system and should be dropped.</returns>
	/// <exception cref="ArgumentException">The path is not absolute on any operating system.</exception>
	internal static bool TryConvert(string path, out AbsoluteFilePath? converted)
	{
		try
		{
			converted = path.As<AbsoluteFilePath>();
			return true;
		}
		catch (ArgumentException) when (IsAbsoluteOnAnotherPlatform(path))
		{
			converted = null;
			return false;
		}
	}

	/// <summary>
	/// Whether a path is absolute on some operating system: a Windows drive path (<c>C:\</c> or <c>C:/</c>),
	/// a UNC path (<c>\\server\share</c>), or a POSIX path starting with <c>/</c>.
	/// </summary>
	/// <param name="path">The path to test.</param>
	/// <returns><see langword="true"/> when the path is absolute on Windows or on a POSIX system.</returns>
	internal static bool IsAbsoluteOnAnotherPlatform(string path) =>
		path is not null && (WindowsAbsolutePattern().IsMatch(path) || path.StartsWith('/'));

	[GeneratedRegex(@"^(?:[A-Za-z]:[\\/]|\\\\[^\\])")]
	private static partial Regex WindowsAbsolutePattern();

	/// <summary>
	/// Reads a JSON array of known paths, dropping and recording those that are absolute only on
	/// another operating system. A fresh instance is used for each import, so <see cref="Dropped"/>
	/// holds that import's paths alone.
	/// </summary>
	internal sealed class KnownPathListConverter : JsonConverter<List<AbsoluteFilePath>>
	{
		/// <summary>
		/// The paths dropped so far, in the order they were read.
		/// </summary>
		internal List<string> Dropped { get; } = [];

		/// <inheritdoc/>
		public override List<AbsoluteFilePath>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			if (reader.TokenType == JsonTokenType.Null)
			{
				return null;
			}

			if (reader.TokenType != JsonTokenType.StartArray)
			{
				throw new JsonException($"Expected an array of paths, found {reader.TokenType}.");
			}

			List<AbsoluteFilePath> paths = [];
			while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
			{
				// A null item is kept, as the default converter kept it, for RepairNullFields to remove.
				if (reader.TokenType == JsonTokenType.Null)
				{
					paths.Add(null!);
					continue;
				}

				if (reader.TokenType != JsonTokenType.String)
				{
					throw new JsonException($"Expected a path string, found {reader.TokenType}.");
				}

				string path = reader.GetString()!;
				if (TryConvert(path, out AbsoluteFilePath? converted))
				{
					paths.Add(converted!);
				}
				else
				{
					Dropped.Add(path);
				}
			}

			return paths;
		}

		/// <inheritdoc/>
		public override void Write(Utf8JsonWriter writer, List<AbsoluteFilePath> value, JsonSerializerOptions options)
		{
			Ensure.NotNull(writer);
			Ensure.NotNull(value);

			writer.WriteStartArray();
			foreach (AbsoluteFilePath path in value)
			{
				writer.WriteStringValue(path?.WeakString);
			}

			writer.WriteEndArray();
		}
	}
}
