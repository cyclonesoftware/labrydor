namespace Labrydor.Hosting.MisplacedPageModule;

/// <summary>Set up incorrectly: one of its pages is outside <c>/console/annex</c>.</summary>
public sealed class AnnexModule : LabrydorHostModule
{
    public override string Id => "annex";
}
