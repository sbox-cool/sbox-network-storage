using Sandbox;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

[TestClass]
public class NetworkStorageCompatibilityTests
{
	[TestMethod]
	public void ApplyCompatibilityMetadata_FiresOnceAndIgnoresMissingOrUnknownValues()
	{
		var seen = new List<string>();
		void Handler( string status ) => seen.Add( status );
		NetworkStorage.OnLibraryStatusChanged += Handler;
		try
		{
			NetworkStorage.ApplyCompatibilityMetadata( null, "supported" );
			seen.Clear();

			NetworkStorage.ApplyCompatibilityMetadata( "0.5.0", "outdated" );
			NetworkStorage.ApplyCompatibilityMetadata( "0.5.0", "outdated" );
			NetworkStorage.ApplyCompatibilityMetadata( null, null );
			NetworkStorage.ApplyCompatibilityMetadata( "", "not-a-status" );

			CollectionAssert.AreEqual( new[] { "outdated" }, seen );
			Assert.AreEqual( "outdated", NetworkStorage.LibraryStatus );
			Assert.AreEqual( "0.5.0", NetworkStorage.ServerVersion );
		}
		finally
		{
			NetworkStorage.OnLibraryStatusChanged -= Handler;
		}
	}

	[TestMethod]
	public void TryReadCompatibilityError_ReturnsTheServerMessageForLibraryErrorsOnly()
	{
		var body = "{\"ok\":false,\"error\":{\"code\":\"LIBRARY_BLOCKED\",\"message\":\"Advisory: X. Update the library and republish the game.\"}}";
		Assert.IsTrue( NetworkStorage.TryReadCompatibilityError( body, out var code, out var message ) );
		Assert.AreEqual( "LIBRARY_BLOCKED", code );
		Assert.AreEqual( "Advisory: X. Update the library and republish the game.", message );

		Assert.IsFalse( NetworkStorage.TryReadCompatibilityError( "{\"error\":{\"code\":\"RATE_LIMITED\",\"message\":\"slow down\"}}", out _, out _ ) );
		Assert.IsFalse( NetworkStorage.TryReadCompatibilityError( "<html>upgrade</html>", out _, out _ ) );
		Assert.IsFalse( NetworkStorage.TryReadCompatibilityError( "", out _, out _ ) );
	}

	[TestMethod]
	public void HasCapability_IsTrueUntilAServerAdvertisesItsCapabilities()
	{
		// A server without capability metadata (0.4.0) keeps every existing feature.
		Assert.IsTrue( NetworkStorage.HasCapability( "records" ) );
		Assert.IsFalse( NetworkStorage.HasCapability( "" ) );
	}

	[TestMethod]
	public void DefaultApiRoot_IsV3()
	{
		// The hosted backend serves /v3 but not /api/{family}, so v3 must stay the default.
		Assert.AreEqual( "v3", NetworkStorage.ApiVersion );
		Assert.IsTrue( NetworkStorage.ApiRoot.EndsWith( "/v3" ) );
	}

	[TestMethod]
	public void EditorEvaluate_MapsEveryStatusToItsPrompt()
	{
		var all = new[] { "records", "endpoints", "queries", "game-values", "auth-sessions", "package-sync" };

		Assert.AreEqual( "error", EditorCompatibility.Evaluate( "blocked", "1.1.0", "1.1.0", null, "0.5.0", all, null ).Level );
		Assert.AreEqual( "error", EditorCompatibility.Evaluate( "unsupported", "1.1.0", "1.1.0", null, "0.5.0", all, "1.2.0" ).Level );

		var deprecated = EditorCompatibility.Evaluate( "deprecated", "1.1.0", "1.1.0", "2027-04-01", "0.5.0", all, null );
		Assert.AreEqual( "modal", deprecated.Level );
		StringAssert.Contains( deprecated.Message, "2027-04-01" );

		Assert.AreEqual( "warning", EditorCompatibility.Evaluate( "outdated", "1.1.0", "1.1.0", null, "0.5.0", all, null ).Level );
		// A server that reports no status (0.4.0) says nothing about this library: only the newer release is news.
		var unknownNewer = EditorCompatibility.Evaluate( "unknown", "1.1.0", "1.2.0", null, "0.5.0", all, null );
		Assert.AreEqual( "info", unknownNewer.Level );
		Assert.IsFalse( unknownNewer.Message.Contains( "outdated" ) );
		Assert.IsNull( EditorCompatibility.Evaluate( "supported", "1.1.0", "1.1.0", null, "0.5.0", all, null ) );
		// No server metadata at all (older server, offline) stays silent.
		Assert.IsNull( EditorCompatibility.Evaluate( "unknown", "1.1.0", null, null, null, null, null ) );
	}

	[TestMethod]
	public void EditorServerWarning_NamesTheFeaturesTheServerLacks()
	{
		var warning = EditorCompatibility.ServerWarning( "0.4.0", new[] { "records", "endpoints" } );
		StringAssert.Contains( warning, "queries" );
		StringAssert.Contains( warning, "game values" );
		StringAssert.Contains( warning, "auth sessions" );
		Assert.IsNull( EditorCompatibility.ServerWarning( null, null ) );
	}

	[TestMethod]
	public void EditorServerWarning_FlagsOldReleasesButNotUnversionedSourceBuilds()
	{
		StringAssert.Contains( EditorCompatibility.ServerWarning( "0.3.9", null ), "older than" );
		// A server built from source reports the placeholder 0.1.0-dev, not its real feature level.
		Assert.IsNull( EditorCompatibility.ServerWarning( "0.1.0-dev", null ) );
		Assert.IsNull( EditorCompatibility.ServerWarning( "0.5.4", null ) );
	}

	[TestMethod]
	public void Updater_ReadsOnlyReleasesWithAVerifiableZip()
	{
		const string Json = """{"tag_name":"v1.4.0","assets":[{"name":"SHA256SUMS","browser_download_url":"https://x/sums"},{"name":"network-storage-1.4.0.zip","browser_download_url":"https://x/zip","digest":"sha256:ab12"}]}""";
		Assert.AreEqual( new LibraryUpdater.Release( "1.4.0", "https://x/zip", "ab12" ), LibraryUpdater.ParseRelease( Json ) );
		Assert.IsNull( LibraryUpdater.ParseRelease( Json.Replace( "sha256:ab12", "" ) ) );
		// The last sbox.game revision release has no assets.
		Assert.IsNull( LibraryUpdater.ParseRelease( """{"tag_name":"r429205","assets":[]}""" ) );

		Assert.IsTrue( LibraryUpdater.IsNewer( "1.10.0", "1.9.0" ) );
		Assert.IsFalse( LibraryUpdater.IsNewer( "1.3.0", "1.3.0" ) );
		Assert.IsFalse( LibraryUpdater.IsNewer( null, "1.3.0" ) );
	}

	[TestMethod]
	public void Updater_ReplacesBothFoldersAndLeavesProjectDataAlone()
	{
		WithProject( root =>
		{
			var (zip, sha) = Archive( ("Code/NetworkStorage/New.cs", "new"), ("Editor/NetworkStorage/Tool.cs", "new") );
			LibraryUpdater.Install( zip, sha, root );

			Assert.AreEqual( "new", File.ReadAllText( Path.Combine( root, "Code/NetworkStorage/New.cs" ) ) );
			Assert.IsFalse( File.Exists( Path.Combine( root, "Code/NetworkStorage/Old.cs" ) ), "a file the new version dropped must not stay behind" );
			Assert.AreEqual( "keep", File.ReadAllText( Path.Combine( root, "Editor/Network Storage/a.endpoint.yml" ) ) );
		} );
	}

	[TestMethod]
	public void Updater_RefusesBadArchivesWithoutTouchingTheInstall()
	{
		WithProject( root =>
		{
			var (good, _) = Archive( ("Code/NetworkStorage/New.cs", "new"), ("Editor/NetworkStorage/Tool.cs", "new") );
			Assert.ThrowsException<InvalidDataException>( () => LibraryUpdater.Install( good, new string( '0', 64 ), root ) );
			foreach ( var files in new[]
			{
				new[] { ("Code/NetworkStorage/New.cs", "new") },
				new[] { ("Code/NetworkStorage/New.cs", "new"), ("Editor/NetworkStorage/../../evil.cs", "x"), ("Editor/NetworkStorage/Tool.cs", "new") },
				new[] { ("Code/NetworkStorage/New.cs", "new"), ("Editor/NetworkStorage/Tool.cs", "new"), ("Code/Game.cs", "x") },
			} )
			{
				var (zip, sha) = Archive( files );
				Assert.ThrowsException<InvalidDataException>( () => LibraryUpdater.Install( zip, sha, root ) );
			}
			Assert.AreEqual( "old", File.ReadAllText( Path.Combine( root, "Code/NetworkStorage/Old.cs" ) ) );
		} );
	}

	private static void WithProject( Action<string> test )
	{
		var root = Directory.CreateTempSubdirectory( "ns-update-" ).FullName;
		try
		{
			foreach ( var (path, text) in new[] { ("Code/NetworkStorage/Old.cs", "old"), ("Editor/NetworkStorage/Tool.cs", "old"), ("Editor/Network Storage/a.endpoint.yml", "keep") } )
			{
				Directory.CreateDirectory( Path.GetDirectoryName( Path.Combine( root, path ) ) );
				File.WriteAllText( Path.Combine( root, path ), text );
			}
			test( root );
		}
		finally
		{
			Directory.Delete( root, true );
		}
	}

	private static (byte[] Zip, string Sha256) Archive( params (string Path, string Text)[] files )
	{
		var stream = new MemoryStream();
		using ( var zip = new ZipArchive( stream, ZipArchiveMode.Create, leaveOpen: true ) )
			foreach ( var (path, text) in files )
			{
				using var writer = new StreamWriter( zip.CreateEntry( path ).Open() );
				writer.Write( text );
			}
		var bytes = stream.ToArray();
		return (bytes, Convert.ToHexString( SHA256.HashData( bytes ) ));
	}
}
