using ASCIIWorld.Core;
using Xunit;

namespace ASCIIWorld.Tests;

public class WorldProjectionTests
{
	public static IEnumerable<object[]> Projections() =>
		Enum.GetValues<Projection>().Select(p => new object[] { p });

	[Theory]
	[MemberData(nameof(Projections))]
	public void InverseUndoesForward(Projection p)
	{
		for (double lat = -85; lat <= 85; lat += 8.5)
			for (double lon = -175; lon <= 175; lon += 17.5)
			{
				(double x, double y) = WorldProjection.Forward(p, lon, lat);
				var back = WorldProjection.Inverse(p, x, y);
				Assert.NotNull(back);
				Assert.InRange(Math.Abs(back.Value.lon - lon), 0, 1e-6);
				Assert.InRange(Math.Abs(back.Value.lat - lat), 0, 1e-6);
			}
	}

	[Theory]
	[MemberData(nameof(Projections))]
	public void ProjectedPointsStayInsideTheExtent(Projection p)
	{
		(double hw, double hh) = WorldProjection.Extent(p);
		for (double lat = -90; lat <= 90; lat += 5)
			for (double lon = -180; lon < 180; lon += 5)
			{
				(double x, double y) = WorldProjection.Forward(p, lon, lat);
				Assert.InRange(x, -hw - 1e-9, hw + 1e-9);
				Assert.InRange(y, -hh - 1e-9, hh + 1e-9);
			}
	}

	[Fact]
	public void MollweidePolesArePoints()
	{
		Assert.NotNull(WorldProjection.Inverse(Projection.Mollweide, 0, 90));
		Assert.Null(WorldProjection.Inverse(Projection.Mollweide, 1, 90));
		Assert.Null(WorldProjection.Inverse(Projection.Mollweide, -90, -90));
	}

	[Fact]
	public void MollweideCornersAreOutsideTheMap()
	{
		Assert.Null(WorldProjection.Inverse(Projection.Mollweide, 179, 89));
		Assert.NotNull(WorldProjection.Inverse(Projection.Mollweide, 0, 89));
	}

	[Theory]
	[MemberData(nameof(Projections))]
	public void CellsMapBackToTheirLongitudeAndLatitude(Projection p)
	{
		var view = WorldView.Centered(p, 30, 1.5, 40, 20);
		for (int dr = -20; dr <= 20; dr += 5)
			for (int dc = -40; dc <= 40; dc += 10)
			{
				var ll = view.LongLatAt(dc, dr);
				if (ll == null)
					continue;
				(double c, double r) = view.CellOf(ll.Value.lon, ll.Value.lat);
				Assert.InRange(Math.Abs(c - dc), 0, 1e-6);
				Assert.InRange(Math.Abs(r - dr), 0, 1e-6);
			}
	}

	[Fact]
	public void CylindricalMapsWrapAcrossTheSeam()
	{
		// Centered on 178 (a grid point at 2 degrees a cell): two cells east, 182, wraps to -178.
		var view = WorldView.Centered(Projection.Equirectangular, 0, 2, 178, 0);
		var east = view.LongLatAt(2, 0);
		Assert.NotNull(east);
		Assert.InRange(east.Value.lon, -178.001, -177.999);
		(double c, double _) = view.CellOf(-178, 0);
		Assert.InRange(c, 1.999, 2.001);
	}

	[Fact]
	public void ViewCentersSnapToTheCellGrid()
	{
		var a = WorldView.Centered(Projection.Equirectangular, 0, 2, 10.4, 5.3);
		var b = WorldView.Centered(Projection.Equirectangular, 0, 2, 10.9, 5.9);
		Assert.Equal(a.PlaneCell(0, 0), b.PlaneCell(0, 0));
	}
}
