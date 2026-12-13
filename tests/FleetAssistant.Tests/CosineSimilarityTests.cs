using FleetAssistant.Api.AI;

namespace FleetAssistant.Tests;

public class CosineSimilarityTests
{
    [Fact]
    public void IdenticalVectors_Are1() => Assert.Equal(1, VectorMath.CosineSimilarity([1f, 2f, 3f], [1f, 2f, 3f]), 6);

    [Fact]
    public void OrthogonalVectors_Are0() => Assert.Equal(0, VectorMath.CosineSimilarity([1f, 0f], [0f, 1f]), 6);

    [Fact]
    public void OppositeVectors_AreMinus1() => Assert.Equal(-1, VectorMath.CosineSimilarity([1f, 2f], [-1f, -2f]), 6);

    [Fact]
    public void ScaleDoesNotMatter() => Assert.Equal(1, VectorMath.CosineSimilarity([1f, 2f], [10f, 20f]), 6);

    [Fact]
    public void ZeroVector_Is0() => Assert.Equal(0, VectorMath.CosineSimilarity([0f, 0f], [1f, 2f]));

    [Fact]
    public void DifferentLengths_Throw() => Assert.Throws<ArgumentException>(() => VectorMath.CosineSimilarity([1f], [1f, 2f]));
}
