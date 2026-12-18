using System;
using System.Collections.Generic;
using CityDriver.Core;
using Xunit;

public class LoopsTests
{
    private readonly List<float> m_X = new List<float> { 0f };
    private readonly List<float> m_Z = new List<float> { 0f };
    private double m_Heading;

    /// <summary>Drives on in 8 m steps, turning by the degrees given over the whole stretch; positive is right.</summary>
    private void Drive(int steps, double degrees = 0)
    {
        for (int i = 0; i < steps; i++)
        {
            m_Heading += degrees * Math.PI / 180 / steps;
            m_X.Add(m_X[m_X.Count - 1] + (float)(8 * Math.Sin(m_Heading)));
            m_Z.Add(m_Z[m_Z.Count - 1] + (float)(8 * Math.Cos(m_Heading)));
        }
    }

    private List<Loop> Find() => Loops.Find(m_X, m_Z);

    [Fact]
    public void StraightRoadHasNoLoop()
    {
        Drive(50);
        Assert.Empty(Find());
    }

    [Fact]
    public void CornersAndHairpinsAreNotLoops()
    {
        Drive(10);
        Drive(4, 90);
        Drive(10);
        Drive(10, -180);
        Drive(10);
        Assert.Empty(Find());
    }

    [Fact]
    public void LoopRampToTheRightIsFound()
    {
        Drive(10);
        Drive(30, 270);
        Drive(10);

        var loop = Assert.Single(Find());
        Assert.True(loop.Right);
        Assert.InRange(loop.Start, 9, 12);
        Assert.InRange(loop.End, 37, 41);
    }

    [Fact]
    public void LoopToTheLeftIsFound()
    {
        Drive(10);
        Drive(30, -270);
        Drive(10);
        Assert.False(Assert.Single(Find()).Right);
    }

    [Fact]
    public void LoopAfterABendTheOtherWayIsFound()
    {
        Drive(10);
        Drive(6, -40);
        Drive(30, 270);
        Assert.True(Assert.Single(Find()).Right);
    }

    [Fact]
    public void SteppingBackAndForthIsNotALoop()
    {
        // Where two roads' centres do not meet, the route can double back for a moment.
        Drive(10);
        foreach (float back in new[] { -3f, 3f, -3f, 3f })
        {
            m_X.Add(m_X[m_X.Count - 1]);
            m_Z.Add(m_Z[m_Z.Count - 1] + back);
        }
        Drive(10);
        Assert.Empty(Find());
    }

    [Fact]
    public void CornersAroundABlockAreNotALoop()
    {
        for (int i = 0; i < 4; i++)
        {
            Drive(3);
            Drive(1, 90);
        }
        Assert.Empty(Find());
    }

    [Fact]
    public void RepeatedPointsDoNotMatter()
    {
        Drive(10);
        Drive(15, 135);
        m_X.Add(m_X[m_X.Count - 1]);
        m_Z.Add(m_Z[m_Z.Count - 1]);
        Drive(15, 135);
        Assert.Single(Find());
    }

    [Fact]
    public void BendsFarApartDoNotAddUp()
    {
        Drive(8, 135);
        Drive(30);
        Drive(8, 135);
        Assert.Empty(Find());
    }
}
