namespace CctvCoverage.Core.Coverage;

public enum CoverageDrawMode
{
    /// <summary>One wedge per camera at its required DORI level (cameras without one fall back to AllBands).</summary>
    RequiredLevelOnly = 0,

    /// <summary>Nested Identify / Recognise / Observe / Detect bands for every camera.</summary>
    AllBands = 1,
}
