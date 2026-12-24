// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.ImageDescriber.Verbs;

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

using CommandLine;

using ktsu.RoundTripStringJsonConverter;
using ktsu.Semantics.Paths;
using ktsu.Semantics.Strings;

[Verb("Export", HelpText = "Export the description database to JSON or CSV.")]
internal sealed class Export : BaseVerb<Export>
{
	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never,
		Converters = { new RoundTripStringJsonConverterFactory() },
	};

	[Option('o', "output", Required = true, HelpText = "Output file path (.json or .csv).")]
	public string OutputPath { get; set; } = string.Empty;

	internal override bool ValidateArgs()
	{
		// The menu runs verbs without CommandLineParser, which is what enforces Required = true
		if (string.IsNullOrWhiteSpace(OutputPath))
		{
			Console.Write("Enter the output file path (.json or .csv): ");
			string? input = ReadPromptPath();
			if (string.IsNullOrEmpty(input))
			{
				Console.WriteLine("No path provided. Aborting.");
				return false;
			}

			OutputPath = input;
		}

		return base.ValidateArgs();
	}

	internal override void Run(Export options)
	{
		Dictionary<string, ImageDescription> descriptions = Program.Settings.Descriptions;

		if (descriptions.Count == 0)
		{
			Console.WriteLine("No descriptions to export.");
			return;
		}

		AbsoluteFilePath? outputFile = TryConvertUserPath(options.OutputPath, static p => p.As<AbsoluteFilePath>());
		if (outputFile is null)
		{
			Failed = true;
			return;
		}

		Action? write = outputFile.FileExtension.WeakString.ToUpperInvariant() switch
		{
			".JSON" => () => ExportJson(outputFile, descriptions),
			".CSV" => () => ExportCsv(outputFile, descriptions),
			_ => null,
		};
		if (write is null)
		{
			Console.WriteLine("Error: Output file must have .json or .csv extension.");
			Failed = true;
			return;
		}

		if (!TryWriteOutput(outputFile, write))
		{
			Failed = true;
			return;
		}

		Console.WriteLine($"Exported {descriptions.Count} description(s) to {outputFile}");
	}

	/// <summary>
	/// Writes the export, or prints why it couldn't and returns false: a missing folder, a read-only
	/// location, or a file another program holds open (such as the previous CSV still open in Excel)
	/// must not end the process or the interactive menu with an unhandled exception.
	/// </summary>
	private static bool TryWriteOutput(AbsoluteFilePath outputPath, Action write)
	{
		try
		{
			write();
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			Console.WriteLine($"Error: cannot write {outputPath}: {ex.Message}");
			return false;
		}
	}

	internal static void ExportJson(AbsoluteFilePath outputPath, Dictionary<string, ImageDescription> descriptions)
	{
		ImageDescription[] entries = [.. descriptions.Values];
		string json = JsonSerializer.Serialize(entries, JsonOptions);

		// No byte order mark: RFC 8259 forbids one, and Python's json.load and Node's JSON.parse
		// reject a file that starts with it
		File.WriteAllText(outputPath.WeakString, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	// Encoding.UTF8 writes a byte order mark, which is what makes Excel read the CSV as UTF-8 rather
	// than the system code page, so non-ASCII descriptions and paths open intact
	private static void ExportCsv(AbsoluteFilePath outputPath, Dictionary<string, ImageDescription> descriptions) =>
		File.WriteAllText(outputPath.WeakString, BuildCsv(descriptions.Values), Encoding.UTF8);

	internal static string BuildCsv(IEnumerable<ImageDescription> descriptions)
	{
		StringBuilder sb = new();
		sb.AppendLine("Hash,SuggestedFileName,KnownPaths,Model,DescribedAt,FileSizeBytes,Description");

		foreach (ImageDescription desc in descriptions)
		{
			// End every path with a line break, which the quoted field keeps and no path contains.
			// "; " would do as a separator only until a folder name contains it.
			string joinedPaths = string.Concat(desc.KnownPaths.Select(p => p.WeakString + KnownPathTerminator));
			string[] fields =
			[
				desc.Hash,
				desc.SuggestedFileName.WeakString,
				joinedPaths,
				desc.Model.WeakString,
				desc.DescribedAt.ToString("O", CultureInfo.InvariantCulture),
				desc.FileSizeBytes.ToString(CultureInfo.InvariantCulture),
				desc.Description,
			];

			// Quote every field: file names may contain commas and quotes, and descriptions
			// usually contain paragraph breaks, so no field is safe to write bare.
			sb.AppendLine(string.Join(',', fields.Select(f => QuoteCsvField(NeutralizeFormula(f)))));
		}

		return sb.ToString();
	}

	internal const char KnownPathTerminator = '\n';

	/// <summary>
	/// The characters that make Excel, LibreOffice Calc and Google Sheets read a cell as a formula.
	/// Quoting the CSV field does not stop that: the quotes only delimit it.
	/// </summary>
	internal static readonly char[] FormulaTriggers = ['=', '+', '-', '@', '\t', '\r'];

	/// <summary>
	/// Prefixes a field that a spreadsheet would evaluate with an apostrophe, the OWASP CSV-injection
	/// neutralization: Excel shows the text and hides the apostrophe. A description is model output
	/// about images that may be untrusted, so it can start with <c>=HYPERLINK(...)</c>.
	/// A field that is already apostrophes followed by a trigger gets one more, so that
	/// <see cref="Import.RestoreFormula"/>, which removes exactly one, gives it back unchanged.
	/// </summary>
	internal static string NeutralizeFormula(string value)
	{
		string afterApostrophes = value.TrimStart('\'');
		return afterApostrophes.Length > 0 && FormulaTriggers.Contains(afterApostrophes[0])
			? "'" + value
			: value;
	}

	private static string QuoteCsvField(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
