using System;
using System.Linq;

/// <summary>
/// File naming for pulled sources. Pure string logic, so the legacy JSON rules can be tested without the engine.
/// </summary>
public static class SyncToolSourceNaming
{
	/// <summary>True when source text is a JSON document (its first non-space character is '{').</summary>
	public static bool IsJsonText( string sourceText ) => (sourceText ?? "").TrimStart().StartsWith( '{' );

	/// <summary>True for a legacy {id}.json source file. A path or a bare file name both work.</summary>
	public static bool IsLegacyJsonFile( string fileName ) => fileName != null && fileName.EndsWith( ".json", StringComparison.OrdinalIgnoreCase );

	/// <summary>
	/// The file name a pull writes when the id's active local source is a legacy JSON file, or null when it is not.
	/// JSON text goes back to that file. YAML goes to {id}.{kind}.yml; the caller then removes the JSON file it replaces.
	/// </summary>
	public static string LegacyJsonTargetFileName( string kind, string id, string activeFileName, bool incomingIsJson )
	{
		if ( !IsLegacyJsonFile( activeFileName ) )
			return null;

		return incomingIsJson ? activeFileName : DefaultFileName( kind, id );
	}

	/// <summary>The YAML file name for a source whose file name is not otherwise known: {id}.{kind}.yml.</summary>
	public static string DefaultFileName( string kind, string id ) => $"{SafeFileName( id )}.{kind}.yml";

	private static string SafeFileName( string value )
	{
		var chars = (value ?? "unknown")
			.Select( ch => char.IsLetterOrDigit( ch ) || ch is '_' or '-' or '.' ? ch : '_' )
			.ToArray();
		var safe = new string( chars ).Trim( '.' );
		return string.IsNullOrWhiteSpace( safe ) ? "unknown" : safe;
	}
}
