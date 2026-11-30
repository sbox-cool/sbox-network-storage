[TestClass]
public class SyncToolSourceNamingTests
{
	[TestMethod]
	public void LegacyJsonStaysJsonWhenPulledTextIsJson()
	{
		Assert.AreEqual( "casekeys.json", SyncToolSourceNaming.LegacyJsonTargetFileName( "collection", "casekeys", "casekeys.json", incomingIsJson: true ) );
	}

	[TestMethod]
	public void LegacyJsonMigratesToYamlWhenPulledTextIsYaml()
	{
		Assert.AreEqual( "casekeys.collection.yml", SyncToolSourceNaming.LegacyJsonTargetFileName( "collection", "casekeys", "casekeys.json", incomingIsJson: false ) );
	}

	[TestMethod]
	public void LegacyJsonExtensionIsMatchedIgnoringCase()
	{
		Assert.AreEqual( "casekeys.JSON", SyncToolSourceNaming.LegacyJsonTargetFileName( "collection", "casekeys", "casekeys.JSON", incomingIsJson: true ) );
		Assert.AreEqual( "casekeys.collection.yml", SyncToolSourceNaming.LegacyJsonTargetFileName( "collection", "casekeys", "casekeys.JSON", incomingIsJson: false ) );
	}

	[TestMethod]
	public void YamlOrMissingActiveSourceKeepsExistingNaming()
	{
		Assert.IsNull( SyncToolSourceNaming.LegacyJsonTargetFileName( "collection", "casekeys", "casekeys.collection.yml", incomingIsJson: true ) );
		Assert.IsNull( SyncToolSourceNaming.LegacyJsonTargetFileName( "collection", "casekeys", "casekeys.collection.yaml", incomingIsJson: false ) );
		Assert.IsNull( SyncToolSourceNaming.LegacyJsonTargetFileName( "collection", "casekeys", null, incomingIsJson: false ) );
	}

	[TestMethod]
	public void JsonTextIsDetectedByLeadingBrace()
	{
		Assert.IsTrue( SyncToolSourceNaming.IsJsonText( "\n  {\"id\":\"casekeys\"}" ) );
		Assert.IsFalse( SyncToolSourceNaming.IsJsonText( "sourceVersion: 1\nkind: collection\n" ) );
		Assert.IsFalse( SyncToolSourceNaming.IsJsonText( null ) );
	}

	[TestMethod]
	public void DefaultFileNameReplacesUnsafeCharacters()
	{
		Assert.AreEqual( "my_col.collection.yml", SyncToolSourceNaming.DefaultFileName( "collection", "my col" ) );
		Assert.AreEqual( "unknown.collection.yml", SyncToolSourceNaming.DefaultFileName( "collection", "..." ) );
	}
}
