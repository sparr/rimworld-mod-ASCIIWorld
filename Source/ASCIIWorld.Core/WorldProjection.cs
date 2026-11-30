using System;

namespace ASCIIWorld.Core
{
	public enum Projection { Equirectangular, EqualArea, Mollweide }

	// Map projections for the flat world map, in degree-like units: x runs
	// over [-180, 180] at the equator and y over [-90, 90] for equirectangular, with the other
	// projections scaled to the same width. Longitudes are relative to the central meridian.
	// EqualArea is Behrmann's cylindrical equal-area projection (standard parallels at 30
	// degrees); Mollweide is equal-area and elliptical.
	public static class WorldProjection
	{
		private const double Deg = Math.PI / 180.0;
		private static readonly double Cos30 = Math.Cos(30.0 * Deg);

		// The projected extent: half the width and half the height.
		public static (double halfWidth, double halfHeight) Extent(Projection p)
		{
			// Equirectangular and Mollweide (scaled to match) span 360 by 180 degrees.
			return p == Projection.EqualArea ? (180.0 * Cos30, 1.0 / Cos30 / Deg) : (180.0, 90.0);
		}

		// v in [-half, half), by whole periods of 2 * half.
		public static double Wrap(double v, double half)
		{
			v = (v + half) % (2.0 * half);
			if (v < 0)
				v += 2.0 * half;
			return v - half;
		}

		// Longitude in [-180, 180).
		public static double WrapLongitude(double lon) => Wrap(lon, 180.0);

		public static (double x, double y) Forward(Projection p, double lon, double lat)
		{
			lon = WrapLongitude(lon);
			lat = Math.Max(-90.0, Math.Min(90.0, lat));
			switch (p)
			{
				case Projection.EqualArea:
					return (lon * Cos30, Math.Sin(lat * Deg) / Cos30 / Deg);
				case Projection.Mollweide:
				{
					double theta = MollweideTheta(lat * Deg);
					return (lon * Math.Cos(theta), 90.0 * Math.Sin(theta));
				}
				default:
					return (lon, lat);
			}
		}

		// The longitude and latitude projected to (x, y), or null outside the map.
		public static (double lon, double lat)? Inverse(Projection p, double x, double y)
		{
			(double hw, double hh) = Extent(p);
			if (y < -hh || y > hh)
				return null;
			switch (p)
			{
				case Projection.EqualArea:
				{
					double s = y * Cos30 * Deg;
					if (s < -1.0 || s > 1.0)
						return null;
					return (WrapLongitude(x / Cos30), Math.Asin(s) / Deg);
				}
				case Projection.Mollweide:
				{
					double theta = Math.Asin(Math.Max(-1.0, Math.Min(1.0, y / 90.0)));
					double c = Math.Cos(theta);
					// The poles are points: only x = 0 maps to them.
					if (c < 1e-9)
						return Math.Abs(x) < 1e-6 ? (0.0, y > 0 ? 90.0 : -90.0) : ((double, double)?)null;
					double lon = x / c;
					if (lon < -180.0 || lon > 180.0)
						return null;
					double lat = Math.Asin(Math.Max(-1.0, Math.Min(1.0, (2.0 * theta + Math.Sin(2.0 * theta)) / Math.PI))) / Deg;
					return (lon, lat);
				}
				default:
					return (WrapLongitude(x), y);
			}
		}

		// Cylindrical projections wrap around in x; Mollweide's edge is the edge of the world.
		public static bool WrapsX(Projection p) => p != Projection.Mollweide;

		// Mollweide's auxiliary angle: 2θ + sin 2θ = π sin φ, by Newton's method.
		private static double MollweideTheta(double phi)
		{
			if (Math.Abs(Math.Abs(phi) - Math.PI / 2.0) < 1e-9)
				return phi;
			double target = Math.PI * Math.Sin(phi);
			double theta = phi;
			for (int i = 0; i < 50; i++)
			{
				double f = 2.0 * theta + Math.Sin(2.0 * theta) - target;
				double d = 2.0 + 2.0 * Math.Cos(2.0 * theta);
				if (Math.Abs(d) < 1e-12)
					break;
				double step = f / d;
				theta -= step;
				if (Math.Abs(step) < 1e-12)
					break;
			}
			return theta;
		}
	}

	// A view of the projected map in whole cells: each cell covers DegreesPerCell of projected
	// units, cell (0, 0) is centered on the projected point (CenterX, CenterY), and column and
	// row offsets count right and down from there. Cells are fixed in the projected plane, so
	// panning moves whole cells and a cell's contents can be cached.
	public struct WorldView
	{
		public Projection Projection;
		public double CentralMeridian;
		public double DegreesPerCell;
		public double CenterX, CenterY;

		public static WorldView Centered(Projection p, double centralMeridian, double degreesPerCell, double lon, double lat)
		{
			(double x, double y) = WorldProjection.Forward(p, lon - centralMeridian, lat);
			// Snap the center to the cell grid, so cells keep their place in the plane.
			x = Math.Round(x / degreesPerCell) * degreesPerCell;
			y = Math.Round(y / degreesPerCell) * degreesPerCell;
			return new WorldView { Projection = p, CentralMeridian = centralMeridian, DegreesPerCell = degreesPerCell, CenterX = x, CenterY = y };
		}

		// The cell's index in the projected plane, for caching.
		public (long, long) PlaneCell(int dc, int dr) =>
			((long)Math.Round(CenterX / DegreesPerCell) + dc, (long)Math.Round(CenterY / DegreesPerCell) - dr);

		public (double lon, double lat)? LongLatAt(int dc, int dr)
		{
			double x = CenterX + dc * DegreesPerCell, y = CenterY - dr * DegreesPerCell;
			(double hw, double _) = WorldProjection.Extent(Projection);
			if (WorldProjection.WrapsX(Projection))
				x = WorldProjection.Wrap(x, hw);
			var ll = WorldProjection.Inverse(Projection, x, y);
			if (ll == null)
				return null;
			return (WorldProjection.WrapLongitude(ll.Value.lon + CentralMeridian), ll.Value.lat);
		}

		// The cell offset of a longitude and latitude, relative to the center, choosing the
		// nearest copy when the map wraps.
		// CellOf rounded to the cell holding the point.
		public (int dc, int dr) NearestCell(double lon, double lat)
		{
			(double c, double r) = CellOf(lon, lat);
			return ((int)Math.Round(c), (int)Math.Round(r));
		}

		public (double dc, double dr) CellOf(double lon, double lat)
		{
			(double x, double y) = WorldProjection.Forward(Projection, lon - CentralMeridian, lat);
			double dx = x - CenterX;
			if (WorldProjection.WrapsX(Projection))
				dx = WorldProjection.Wrap(dx, WorldProjection.Extent(Projection).halfWidth);
			return (dx / DegreesPerCell, (CenterY - y) / DegreesPerCell);
		}
	}
}
