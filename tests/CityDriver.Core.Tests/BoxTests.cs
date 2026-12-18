using System;
using CityDriver.Core;
using Xunit;

public class BoxTests
{
    private static Box Car(float x, float z, float yaw = 0f) => new Box(x, z, yaw, 1f, 2f);

    [Fact]
    public void CarsSideBySideDoNotTouch() => Assert.Equal(0f, Box.Depth(Car(0f, 0f), Car(2.1f, 0f)));

    [Fact]
    public void CarsNoseToTailDoNotTouch() => Assert.Equal(0f, Box.Depth(Car(0f, 0f), Car(0f, 4.1f)));

    [Fact]
    public void DepthIsTheSmallestOverlap() => Assert.Equal(0.5f, Box.Depth(Car(0f, 0f), Car(1.5f, 0f)), 3);

    [Fact]
    public void TurnedCarReachesFurtherSideways()
    {
        // Lengthwise east, the second car's nose reaches 2 m towards the first.
        var turned = Car(2.8f, 0f, (float)Math.PI / 2);
        Assert.Equal(0.2f, Box.Depth(Car(0f, 0f), turned), 3);
    }

    [Fact]
    public void CornersApartDiagonallyDoNotTouch() =>
        Assert.Equal(0f, Box.Depth(Car(0f, 0f), Car(2.6f, 3.6f, (float)Math.PI / 4)));
}
