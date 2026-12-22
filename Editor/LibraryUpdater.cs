using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Editor;
using Sandbox;

/// <summary>
/// Updates the library inside a project. s&amp;box 26.12 removed Library Manager, so the library is plain source in
/// <c>Code/NetworkStorage</c> and <c>Editor/NetworkStorage</c>, and its GitHub releases are the update channel.
/// </summary>
public static class LibraryUpdater
{
	public const string CodeFolder = "Code/NetworkStorage";
	public const string EditorFolder = "Editor/NetworkStorage";
	public const string ReleasesUrl = "https://github.com/sbox-cool/sbox-network-storage/releases";

	// The plain download URL: the GitHub API allows only 60 anonymous requests an hour per address.
	private const string LatestChecksumsUrl = ReleasesUrl + "/latest/download/SHA256SUMS";
	private static readonly string[] Folders = { CodeFolder, EditorFolder };
	private static readonly HttpClient _http = CreateClient();
	private static bool _busy;

	public sealed record Release( string Version, string DownloadUrl, string Sha256 );

	private static HttpClient CreateClient()
	{
		var client = new HttpClient { Timeout = TimeSpan.FromSeconds( 60 ) };
		client.DefaultRequestHeaders.UserAgent.ParseAdd( $"sbox-network-storage/{NetworkStorage.LibraryVersion}" );
		return client;
	}

	/// <summary>The newest release that carries an installable zip, or null when there is none.</summary>
	public static async Task<Release> FetchLatestAsync()
	{
		using var response = await _http.GetAsync( LatestChecksumsUrl );
		if ( response.StatusCode == HttpStatusCode.NotFound ) return null;
		response.EnsureSuccessStatusCode();
		return ParseChecksums( await response.Content.ReadAsStringAsync() );
	}

	/// <summary>Reads the library zip's line in a release's SHA256SUMS, or null when it lists none.</summary>
	public static Release ParseChecksums( string checksums )
	{
		var match = Regex.Match( checksums ?? "", @"^([0-9a-f]{64})  (network-storage-(\d+\.\d+\.\d+)\.zip)\r?$", RegexOptions.Multiline );
		if ( !match.Success ) return null;
		var version = match.Groups[3].Value;
		return new Release( version, $"{ReleasesUrl}/download/v{version}/{match.Groups[2].Value}", match.Groups[1].Value );
	}

	public static bool IsNewer( string candidate, string installed )
		=> Version.TryParse( candidate, out var a ) && Version.TryParse( installed, out var b ) && a > b;

	[Menu( "Editor", "Network Storage/Check for Updates" )]
	public static async void CheckForUpdates()
	{
		if ( _busy ) return;
		_busy = true;
		try
		{
			var release = await FetchLatestAsync();
			if ( release is null || !IsNewer( release.Version, NetworkStorage.LibraryVersion ) )
			{
				MessageDialog.Show( "Network Storage", $"Version {NetworkStorage.LibraryVersion} is up to date.", "" );
				return;
			}

			ConfirmDialog.Show( "Update Network Storage",
				$"Replace version {NetworkStorage.LibraryVersion} with {release.Version}? {CodeFolder} and {EditorFolder} are overwritten. Endpoints, collections and keys are kept.",
				() => _ = UpdateAsync( release ), "Changes you made inside those two folders are lost." );
		}
		catch ( Exception ex )
		{
			MessageDialog.Show( "Network Storage", "The update check failed.", $"{ex.Message}\n\nReleases: {ReleasesUrl}" );
		}
		finally
		{
			_busy = false;
		}
	}

	private static async Task UpdateAsync( Release release )
	{
		try
		{
			var archive = await _http.GetByteArrayAsync( release.DownloadUrl );
			Install( archive, release.Sha256, SyncToolConfig.ProjectRoot );
			MessageDialog.Show( "Network Storage", $"Version {release.Version} is installed.", "Restart the editor to load the new menus and tools." );
		}
		catch ( Exception ex )
		{
			MessageDialog.Show( "Network Storage", "The update was not installed. The previous version is still in place.", $"{ex.Message}\n\nReleases: {ReleasesUrl}" );
		}
	}

	/// <summary>
	/// Replaces the contents of both library folders with the archive's. Everything is verified and extracted first, and
	/// the old files come back if replacing them fails, so a project is never left with half a library.
	/// </summary>
	public static void Install( byte[] archive, string sha256, string projectRoot )
	{
		var actual = Convert.ToHexString( SHA256.HashData( archive ) );
		if ( !string.Equals( actual, sha256, StringComparison.OrdinalIgnoreCase ) )
			throw new InvalidDataException( $"The download does not match its published SHA-256 ({sha256})." );

		// .sbox is local data that s&box projects ignore in git.
		var work = Path.Combine( projectRoot, ".sbox", "network-storage-update" );
		if ( Directory.Exists( work ) ) Directory.Delete( work, true );
		var incoming = Path.Combine( work, "new" );
		var previous = Path.Combine( work, "previous" );

		using ( var zip = new ZipArchive( new MemoryStream( archive ) ) )
		{
			foreach ( var entry in zip.Entries )
			{
				if ( entry.FullName.EndsWith( '/' ) ) continue;
				if ( !Folders.Any( f => entry.FullName.StartsWith( f + "/", StringComparison.Ordinal ) ) || entry.FullName.Split( '/', '\\' ).Contains( ".." ) )
					throw new InvalidDataException( $"The archive contains an unexpected path: {entry.FullName}" );
				var destination = Path.Combine( incoming, entry.FullName );
				Directory.CreateDirectory( Path.GetDirectoryName( destination ) );
				entry.ExtractToFile( destination );
			}
		}
		foreach ( var folder in Folders )
			if ( !Directory.Exists( Path.Combine( incoming, folder ) ) )
				throw new InvalidDataException( $"The archive has no {folder} folder." );

		foreach ( var folder in Folders )
			Mirror( Path.Combine( projectRoot, folder ), Path.Combine( previous, folder ) );
		try
		{
			foreach ( var folder in Folders )
				Mirror( Path.Combine( incoming, folder ), Path.Combine( projectRoot, folder ) );
		}
		catch
		{
			foreach ( var folder in Folders )
				Mirror( Path.Combine( previous, folder ), Path.Combine( projectRoot, folder ) );
			throw;
		}
	}

	/// <summary>
	/// Makes the files under <paramref name="to"/> match <paramref name="from"/>. Works on files because the editor keeps
	/// the project's folders open for change notifications, and Windows refuses to move an open folder.
	/// </summary>
	private static void Mirror( string from, string to )
	{
		Directory.CreateDirectory( from );
		Directory.CreateDirectory( to );
		foreach ( var file in Directory.GetFiles( to, "*", SearchOption.AllDirectories ) )
			if ( !File.Exists( Path.Combine( from, Path.GetRelativePath( to, file ) ) ) )
				File.Delete( file );
		foreach ( var file in Directory.GetFiles( from, "*", SearchOption.AllDirectories ) )
		{
			var target = Path.Combine( to, Path.GetRelativePath( from, file ) );
			Directory.CreateDirectory( Path.GetDirectoryName( target ) );
			File.Copy( file, target, true );
		}
	}
}
