// =========================================================================================
// Tool Name:    icPA - Measure
// Class:        Measure
// Category:     Drawing Tool
// Version:      1.0.0
// Platform:     NinjaTrader 8.1+
// Author:       Istvan Cebrian
// Brand:        icPriceAction
// Website:      https://icpriceaction.com
// Repository:   https://github.com/icPriceAction/measure
// YouTube:      https://youtube.com/@icPriceAction
// Support:      https://buymeacoffee.com/icpriceaction
//
// License:      Free for personal trading use. Commercial resale, redistribution,
//               or repackaging is strictly prohibited. See LICENSE in official repository.
//
// Description:  A measuring tool that draws a rectangle over the area you select. The vertical arrow
//               shows the price move in ticks, points and currency for your number of contracts; the
//               horizontal arrow shows the duration, bar count, start time and end time.
//
// Changelog:
//   v1.0.0 (2026-12-23) - Initial public release. Cleaned and optimized by icPriceAction.
// =========================================================================================
//
// Usage notes
//   - Click the first corner, move the mouse, click the second corner.
//   - Drag any corner to resize. Drag an edge, an arrow or a label to move. The inside of the
//     rectangle is not clickable, so the bars underneath stay usable.
//   - Height snaps to whole ticks and width snaps to bars. Past the last bar, it stops at the last bar.
//   - Times are the bars' own timestamps. NinjaTrader stamps a bar with its closing time.
//   - The currency value is gross: commission and fees are not included.
//   - "Temporary" removes the measurement on the next left-click on the chart.
//
#region Using declarations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Serialization;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.Gui;
using NinjaTrader.Gui.Chart;
using NinjaTrader.Gui.Tools;
#endregion

namespace NinjaTrader.NinjaScript.DrawingTools.icPA
{
	[Gui.CategoryOrder("1. General", 1)]
	[Gui.CategoryOrder("2. Visuals", 2)]
	public class Measure : DrawingTool
	{
		private const double	CornerSensitivity	= 12;
		private const double	EdgeSensitivity		= 6;
		private const float		LabelGap			= 8f;
		private const float		LabelPadX			= 9f;
		private const float		LabelPadY			= 5f;
		private const float		ArrowHead			= 6f;

		// Everything needed to draw one measurement, already snapped to ticks and bars. Pixels are chart render pixels.
		private struct Measurement
		{
			public float	StartX, StartY, EndX, EndY;
			public double	StartPrice, EndPrice;
			public DateTime	FirstTime, LastTime;
			public long		Ticks;
			public double	Points;
			public double	Value;
			public int		BarCount;
			public bool		BarCountKnown;
			public bool		IsIntraday;
			public MasterInstrument	Master;

			public bool		IsUp	{ get { return EndPrice >= StartPrice; } }
			public float	Left	{ get { return Math.Min(StartX, EndX); } }
			public float	Right	{ get { return Math.Max(StartX, EndX); } }
			public float	Top		{ get { return Math.Min(StartY, EndY); } }
			public float	Bottom	{ get { return Math.Max(StartY, EndY); } }
			public float	MidX	{ get { return (StartX + EndX) / 2f; } }
			public float	MidY	{ get { return (StartY + EndY) / 2f; } }
		}

		// One label's text layout, rebuilt only when its text changes.
		private sealed class CachedText
		{
			private string	title;
			private string	detail;

			public SharpDX.DirectWrite.TextLayout	Layout	{ get; private set; }
			public float							Width	{ get; private set; }
			public float							Height	{ get; private set; }

			// Two centered lines, the first one emphasized. The detail line is optional.
			public void Set(string newTitle, string newDetail, SharpDX.DirectWrite.TextFormat format)
			{
				if (Layout != null && !Layout.IsDisposed && title == newTitle && detail == newDetail)
					return;

				Release();
				title	= newTitle;
				detail	= newDetail;

				string content	= detail == null ? title : title + "\n" + detail;
				Layout			= new SharpDX.DirectWrite.TextLayout(NinjaTrader.Core.Globals.DirectWriteFactory, content, format, 1000, 200);
				if (detail != null)
					Layout.SetFontWeight(SharpDX.DirectWrite.FontWeight.SemiBold, new SharpDX.DirectWrite.TextRange(0, title.Length));

				Width					= (float)Math.Ceiling(Layout.Metrics.WidthIncludingTrailingWhitespace) + 1;
				Height					= (float)Math.Ceiling(Layout.Metrics.Height);
				Layout.MaxWidth			= Width;
				Layout.MaxHeight		= Height;
				Layout.TextAlignment	= SharpDX.DirectWrite.TextAlignment.Center;
			}

			public void Release()
			{
				if (Layout != null)
					Layout.Dispose();
				Layout = null;
			}
		}

		// The anchors being dragged. A corner can take its X from one anchor and its Y from the other.
		private ChartAnchor							editX;
		private ChartAnchor							editY;

		private readonly List<SharpDX.RectangleF>	labelAreas = new List<SharpDX.RectangleF>();

		// Render resources, kept between frames and rebuilt only when the render target, a color, the font or the text changes.
		private readonly DeviceBrush				upDevice		= new DeviceBrush();
		private readonly DeviceBrush				downDevice		= new DeviceBrush();
		private readonly DeviceBrush				textDevice		= new DeviceBrush();
		private readonly CachedText					priceText		= new CachedText();
		private readonly CachedText					timeText		= new CachedText();
		private readonly CachedText					upperText		= new CachedText();
		private readonly CachedText					lowerText		= new CachedText();
		private readonly CachedText					firstText		= new CachedText();
		private readonly CachedText					lastText		= new CachedText();
		private SharpDX.DirectWrite.TextFormat		textFormat;
		private FontFamily							formatFamily;
		private double								formatSize;
		private bool								formatBold;
		private bool								formatItalic;
		private ChartControl						renderChart;

		// The values the label texts were last built from.
		private Measurement							shown;
		private bool								hasShown;
		private int									shownContracts;
		private bool								shownBarCount;

		// Temporary mode
		private ChartControl						hookedChart;
		private bool								hookPending;

		#region Lifecycle

		protected override void OnStateChange()
		{
			if (State == State.SetDefaults)
			{
				Name			= "icPA - Measure";
				Description		= "Measuring tool that draws a rectangle over the area you select. The vertical arrow shows ticks, points and currency value for your number of contracts; the horizontal arrow shows duration, bar count, start time and end time."
								+ "\r\nDeveloped by Istvan Cebrian | https://icpriceaction.com"
								+ "\nSupport this free tool: https://buymeacoffee.com/icpriceaction";
				DrawingState	= DrawingState.Building;

				StartAnchor		= new ChartAnchor { DisplayName = "Start", IsEditing = true, DrawingTool = this };
				EndAnchor		= new ChartAnchor { DisplayName = "End", IsEditing = true, DrawingTool = this };

				Contracts		= 1;
				Temporary		= false;

				ShowPriceLabel	= true;
				ShowTimeLabel	= true;
				ShowBarCount	= true;
				ShowArrows		= true;
				ShowEdgeTags	= true;

				UpBrush			= FrozenBrush(134, 207, 176);
				DownBrush		= FrozenBrush(242, 160, 138);
				LabelTextBrush	= FrozenBrush(31, 41, 55);
				FillOpacity		= 18;
				LineWidth		= 1.5f;
				LabelFont		= new SimpleFont("Segoe UI", 12);
			}
			else if (State == State.Terminated)
			{
				// Runs on the chart's UI thread, so nothing is released while a frame is being drawn.
				// Instances that never reached a chart have nothing to release.
				ChartControl chart = hookedChart ?? renderChart;
				if (chart != null)
					chart.Dispatcher.InvokeAsync(() =>
					{
						Unhook();
						ReleaseRenderResources();
					});
			}
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			ReleaseRenderResources();
		}

		// Safe to call more than once; everything is rebuilt if the tool is drawn again.
		private void ReleaseRenderResources()
		{
			upDevice.RenderTarget	= null;
			downDevice.RenderTarget	= null;
			textDevice.RenderTarget	= null;
			ReleaseText();
			renderChart				= null;
		}

		private void ReleaseText()
		{
			priceText.Release();
			timeText.Release();
			upperText.Release();
			lowerText.Release();
			firstText.Release();
			lastText.Release();

			if (textFormat != null)
				textFormat.Dispose();
			textFormat	= null;
			hasShown	= false;
		}

		private static Brush FrozenBrush(byte r, byte g, byte b)
		{
			SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
			brush.Freeze();
			return brush;
		}

		// Small rectangle with a crosshair, in the theme's text color. Built fresh each time because a visual can only have one parent.
		public override object Icon
		{
			get
			{
				try
				{
					Brush stroke = Application.Current != null ? Application.Current.TryFindResource("FontControlBrush") as Brush : null;
					Grid icon = new Grid { Width = 16, Height = 16 };
					icon.Children.Add(new System.Windows.Shapes.Path
					{
						Data				= Geometry.Parse("M 1.5,2.5 H 14.5 V 13.5 H 1.5 Z M 8,11.5 V 4.5 M 6.5,6 L 8,4.5 L 9.5,6 M 3.5,8 H 12.5 M 11,6.5 L 12.5,8 L 11,9.5"),
						Stroke				= stroke ?? Brushes.Gray,
						StrokeThickness		= 1,
						SnapsToDevicePixels	= true
					});
					return icon;
				}
				catch
				{
					return NinjaTrader.Gui.Tools.Icons.DrawPencil;
				}
			}
		}

		#endregion

		#region Snapping and measuring

		public override IEnumerable<ChartAnchor> Anchors
		{
			get { return new[] { StartAnchor, EndAnchor }; }
		}

		private ChartBars GetMeasuredBars(ChartControl chartControl)
		{
			ChartBars chartBars = GetAttachedToChartBars();
			if (chartBars == null && chartControl != null && chartControl.BarsArray != null && chartControl.BarsArray.Count > 0)
				chartBars = chartControl.BarsArray[0];

			return chartBars != null && chartBars.Bars != null && chartBars.Bars.Count > 0 ? chartBars : null;
		}

		// The bar an anchor sits on. The lookup by time can land on a neighbor when several bars share
		// a timestamp (common on tick charts), so it is refined to the bar closest to the anchor's position.
		private static int GetBarIndex(ChartControl chartControl, ChartBars chartBars, ChartAnchor anchor, double anchorX)
		{
			int last	= chartBars.Bars.Count - 1;
			int index	= Math.Max(0, Math.Min(last, chartBars.GetBarIdxByTime(chartControl, anchor.Time)));

			double distance = Math.Abs(chartControl.GetXByBarIndex(chartBars, index) - anchorX);
			for (int step = -1; step <= 1; step += 2)
			{
				for (int i = 0; i < 200; i++)
				{
					int next = index + step;
					if (next < 0 || next > last)
						break;
					double nextDistance = Math.Abs(chartControl.GetXByBarIndex(chartBars, next) - anchorX);
					if (nextDistance >= distance)
						break;
					index		= next;
					distance	= nextDistance;
				}
			}

			return index;
		}

		private bool TryMeasure(ChartControl chartControl, ChartScale chartScale, out Measurement result)
		{
			result = new Measurement();

			ChartBars chartBars = GetMeasuredBars(chartControl);
			if (chartBars == null || chartScale == null)
				return false;

			MasterInstrument master = chartBars.Bars.Instrument.MasterInstrument;
			if (master.TickSize <= 0)
				return false;

			ChartPanel	panel		= chartControl.ChartPanels[chartScale.PanelIndex];
			Point		startPoint	= StartAnchor.GetPoint(chartControl, panel, chartScale);
			Point		endPoint	= EndAnchor.GetPoint(chartControl, panel, chartScale);
			int			startIndex	= GetBarIndex(chartControl, chartBars, StartAnchor, startPoint.X);
			int			endIndex	= GetBarIndex(chartControl, chartBars, EndAnchor, endPoint.X);

			// When the chart no longer loads the bars that were measured, keep the saved times and drop the bar count.
			DateTime	firstLoaded		= chartBars.Bars.GetTime(0);
			bool		startLoaded		= StartAnchor.Time >= firstLoaded || startIndex > 0;
			bool		endLoaded		= EndAnchor.Time >= firstLoaded || endIndex > 0;
			DateTime	startTime		= startLoaded ? chartBars.Bars.GetTime(startIndex) : StartAnchor.Time;
			DateTime	endTime			= endLoaded ? chartBars.Bars.GetTime(endIndex) : EndAnchor.Time;

			double		startPrice		= master.RoundToTickSize(StartAnchor.Price);
			double		endPrice		= master.RoundToTickSize(EndAnchor.Price);
			long		ticks			= (long)Math.Round(Math.Abs(endPrice - startPrice) / master.TickSize);
			double		points			= Math.Round(ticks * master.TickSize, 10);

			result = new Measurement
			{
				StartX			= chartControl.GetXByBarIndex(chartBars, startIndex),
				EndX			= chartControl.GetXByBarIndex(chartBars, endIndex),
				StartY			= chartScale.GetYByValue(startPrice),
				EndY			= chartScale.GetYByValue(endPrice),
				StartPrice		= startPrice,
				EndPrice		= endPrice,
				FirstTime		= startTime <= endTime ? startTime : endTime,
				LastTime		= startTime <= endTime ? endTime : startTime,
				Ticks			= ticks,
				Points			= points,
				Value			= points * master.PointValue * Math.Max(1, Contracts),
				BarCount		= Math.Abs(endIndex - startIndex),
				BarCountKnown	= startLoaded && endLoaded,
				IsIntraday		= chartBars.Bars.BarsType.IsIntraday,
				Master			= master
			};
			return true;
		}

		// Stores the snapped position in the anchors once a click or drag is finished.
		private void SnapAnchors(ChartControl chartControl, ChartScale chartScale)
		{
			Measurement m;
			if (!TryMeasure(chartControl, chartScale, out m) || !m.BarCountKnown)
				return;

			StartAnchor.UpdateFromPoint(new Point(m.StartX, m.StartY), chartControl, chartScale);
			EndAnchor.UpdateFromPoint(new Point(m.EndX, m.EndY), chartControl, chartScale);

			// Set last: a price converted back from whole pixels would not be exact.
			StartAnchor.Price	= m.StartPrice;
			EndAnchor.Price		= m.EndPrice;
		}

		#endregion

		#region Mouse

		public override Cursor GetCursor(ChartControl chartControl, ChartPanel chartPanel, ChartScale chartScale, Point point)
		{
			switch (DrawingState)
			{
				case DrawingState.Building:	return Cursors.Pen;
				case DrawingState.Moving:	return IsLocked ? Cursors.No : Cursors.SizeAll;
				case DrawingState.Editing:	return IsLocked ? Cursors.No : Cursors.Cross;
			}

			Measurement m;
			if (!TryMeasure(chartControl, chartScale, out m))
				return null;

			ChartAnchor x, y;
			if (FindCorner(m, point, out x, out y))
			{
				if (IsLocked)
					return Cursors.Arrow;
				bool left	= Math.Abs(point.X - m.Left) <= Math.Abs(point.X - m.Right);
				bool top	= Math.Abs(point.Y - m.Top) <= Math.Abs(point.Y - m.Bottom);
				return left == top ? Cursors.SizeNWSE : Cursors.SizeNESW;
			}

			return IsOnBody(m, point) ? (IsLocked ? Cursors.Arrow : Cursors.SizeAll) : null;
		}

		private bool FindCorner(Measurement m, Point p, out ChartAnchor x, out ChartAnchor y)
		{
			x = null;
			y = null;
			double best = CornerSensitivity;

			for (int i = 0; i < 4; i++)
			{
				// Real anchors first, so they win when corners overlap.
				bool	startX		= i == 0 || i == 2;
				bool	startY		= i == 0 || i == 3;
				double	dx			= p.X - (startX ? m.StartX : m.EndX);
				double	dy			= p.Y - (startY ? m.StartY : m.EndY);
				double	distance	= Math.Sqrt(dx * dx + dy * dy);
				if (distance < best)
				{
					best	= distance;
					x		= startX ? StartAnchor : EndAnchor;
					y		= startY ? StartAnchor : EndAnchor;
				}
			}

			return x != null;
		}

		private bool IsOnBody(Measurement m, Point p)
		{
			foreach (SharpDX.RectangleF area in labelAreas)
				if (p.X >= area.Left && p.X <= area.Right && p.Y >= area.Top && p.Y <= area.Bottom)
					return true;

			const double s = EdgeSensitivity;
			if (p.X < m.Left - s || p.X > m.Right + s || p.Y < m.Top - s || p.Y > m.Bottom + s)
				return false;

			bool onEdge		= Math.Abs(p.X - m.Left) <= s || Math.Abs(p.X - m.Right) <= s || Math.Abs(p.Y - m.Top) <= s || Math.Abs(p.Y - m.Bottom) <= s;
			bool onArrow	= ShowArrows && (Math.Abs(p.X - m.MidX) <= s || Math.Abs(p.Y - m.MidY) <= s);
			return onEdge || onArrow;
		}

		public override Point[] GetSelectionPoints(ChartControl chartControl, ChartScale chartScale)
		{
			Measurement m;
			if (!TryMeasure(chartControl, chartScale, out m))
				return new Point[0];

			return new[]
			{
				new Point(m.StartX, m.StartY),
				new Point(m.EndX, m.StartY),
				new Point(m.EndX, m.EndY),
				new Point(m.StartX, m.EndY)
			};
		}

		public override void OnMouseDown(ChartControl chartControl, ChartPanel chartPanel, ChartScale chartScale, ChartAnchor dataPoint)
		{
			if (DrawingState == DrawingState.Building)
			{
				if (StartAnchor.IsEditing)
				{
					dataPoint.CopyDataValues(StartAnchor);
					dataPoint.CopyDataValues(EndAnchor);
					StartAnchor.IsEditing = false;
				}
				else if (EndAnchor.IsEditing)
				{
					dataPoint.CopyDataValues(EndAnchor);
					EndAnchor.IsEditing	= false;
					SnapAnchors(chartControl, chartScale);
					DrawingState		= DrawingState.Normal;
					IsSelected			= false;
				}
				return;
			}

			if (DrawingState != DrawingState.Normal)
				return;

			Point		point	= dataPoint.GetPoint(chartControl, chartPanel, chartScale);
			Measurement m;
			if (!TryMeasure(chartControl, chartScale, out m))
				return;

			if (FindCorner(m, point, out editX, out editY))
			{
				if (IsLocked)
				{
					editX = null;
					editY = null;
					return;
				}
				editX.IsEditing	= true;
				editY.IsEditing	= true;
				DrawingState	= DrawingState.Editing;
			}
			else if (IsOnBody(m, point))
			{
				if (!IsLocked)
					DrawingState = DrawingState.Moving;
			}
			else
				IsSelected = false;
		}

		public override void OnMouseMove(ChartControl chartControl, ChartPanel chartPanel, ChartScale chartScale, ChartAnchor dataPoint)
		{
			if (IsLocked && DrawingState != DrawingState.Building)
				return;

			if (DrawingState == DrawingState.Building)
			{
				if (!StartAnchor.IsEditing && EndAnchor.IsEditing)
					dataPoint.CopyDataValues(EndAnchor);
			}
			else if (DrawingState == DrawingState.Editing && editX != null && editY != null)
			{
				editX.Time		= dataPoint.Time;
				editX.SlotIndex	= dataPoint.SlotIndex;
				editY.Price		= dataPoint.Price;
			}
			else if (DrawingState == DrawingState.Moving)
			{
				foreach (ChartAnchor anchor in Anchors)
					anchor.MoveAnchor(InitialMouseDownAnchor, dataPoint, chartControl, chartPanel, chartScale, this);
			}
		}

		public override void OnMouseUp(ChartControl chartControl, ChartPanel chartPanel, ChartScale chartScale, ChartAnchor dataPoint)
		{
			if (DrawingState != DrawingState.Editing && DrawingState != DrawingState.Moving)
				return;

			StartAnchor.IsEditing	= false;
			EndAnchor.IsEditing		= false;
			editX					= null;
			editY					= null;
			SnapAnchors(chartControl, chartScale);
			DrawingState			= DrawingState.Normal;
		}

		#endregion

		#region Temporary mode

		// Watches for the next left-click on the chart. Hooked after the current mouse event has finished,
		// so the click that completes the measurement never removes it.
		private void UpdateTemporaryHook(ChartControl chartControl)
		{
			bool wanted = Temporary && DrawingState == DrawingState.Normal;

			if (!wanted && hookedChart != null)
				Unhook();
			else if (wanted && hookedChart == null && !hookPending)
			{
				hookPending = true;
				chartControl.Dispatcher.InvokeAsync(() =>
				{
					hookPending = false;
					if (!Temporary || hookedChart != null || State >= State.Terminated)
						return;
					hookedChart = chartControl;
					hookedChart.PreviewMouseLeftButtonDown += OnChartClick;
				}, DispatcherPriority.Background);
			}
		}

		private void Unhook()
		{
			if (hookedChart != null)
				hookedChart.PreviewMouseLeftButtonDown -= OnChartClick;
			hookedChart = null;
		}

		private void OnChartClick(object sender, MouseButtonEventArgs e)
		{
			ChartControl chart = hookedChart;
			Unhook();
			if (chart == null || State >= State.Terminated)
				return;

			// Removed after the chart has handled the click, so the click still does its normal job.
			chart.Dispatcher.InvokeAsync(() => RemoveFromChart(chart), DispatcherPriority.Background);
		}

		// NinjaScript has no documented way for a hand-made drawing to remove itself, so the chart's own
		// RemoveDrawingTool method is located by reflection (same approach as icPA - Drawing Toolbar).
		private void RemoveFromChart(ChartControl chart)
		{
			try
			{
				MethodInfo remove = typeof(ChartControl)
					.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
					.FirstOrDefault(m =>
					{
						if (m.Name != "RemoveDrawingTool")
							return false;
						ParameterInfo[] p = m.GetParameters();
						return p.Length >= 1
							&& p[0].ParameterType.IsAssignableFrom(typeof(DrawingTool))
							&& p.Skip(1).All(x => x.ParameterType == typeof(bool));
					});

				if (remove == null)
				{
					Temporary = false;
					Print(Name + ": this NinjaTrader version doesn't let the tool remove itself; the measurement stays until you delete it.");
					return;
				}

				object[] args = new object[remove.GetParameters().Length];
				args[0] = this;
				for (int i = 1; i < args.Length; i++)
					args[i] = false;
				remove.Invoke(chart, args);
				chart.InvalidateVisual();
			}
			catch (Exception ex)
			{
				Temporary = false;
				Print(string.Format("{0}: could not remove the temporary measurement ({1})", Name, (ex.InnerException ?? ex).Message));
			}
		}

		#endregion

		#region Visibility and scaling

		public override bool IsVisibleOnChart(ChartControl chartControl, ChartScale chartScale, DateTime firstTimeOnChart, DateTime lastTimeOnChart)
		{
			if (DrawingState == DrawingState.Building)
				return true;

			DateTime first	= StartAnchor.Time <= EndAnchor.Time ? StartAnchor.Time : EndAnchor.Time;
			DateTime last	= StartAnchor.Time <= EndAnchor.Time ? EndAnchor.Time : StartAnchor.Time;
			return first <= lastTimeOnChart && last >= firstTimeOnChart;
		}

		public override void OnCalculateMinMax()
		{
			MinValue = double.MaxValue;
			MaxValue = double.MinValue;

			if (!IsVisible || StartAnchor.IsEditing && EndAnchor.IsEditing)
				return;

			MinValue = Math.Min(StartAnchor.Price, EndAnchor.Price);
			MaxValue = Math.Max(StartAnchor.Price, EndAnchor.Price);
		}

		#endregion

		#region Rendering

		public override void OnRender(ChartControl chartControl, ChartScale chartScale)
		{
			renderChart = chartControl;
			UpdateTemporaryHook(chartControl);
			labelAreas.Clear();

			// Nothing to show until the first corner is placed.
			if (StartAnchor.IsEditing && DrawingState == DrawingState.Building)
				return;

			Measurement m;
			if (!TryMeasure(chartControl, chartScale, out m))
				return;

			ChartPanel	panel	= chartControl.ChartPanels[chartScale.PanelIndex];
			DeviceBrush	device	= m.IsUp ? upDevice : downDevice;
			PrepareBrush(device, (m.IsUp ? UpBrush : DownBrush) ?? Brushes.Gray);
			PrepareBrush(textDevice, LabelTextBrush ?? Brushes.Black);

			SharpDX.Direct2D1.Brush color	= device.BrushDX;
			SharpDX.Direct2D1.Brush text	= textDevice.BrushDX;
			if (color == null || text == null)
				return;

			PrepareTexts(m);

			SharpDX.Direct2D1.AntialiasMode oldMode = RenderTarget.AntialiasMode;
			RenderTarget.AntialiasMode = SharpDX.Direct2D1.AntialiasMode.PerPrimitive;

			try
			{
				SharpDX.RectangleF box = new SharpDX.RectangleF(m.Left, m.Top, Math.Max(1f, m.Right - m.Left), Math.Max(1f, m.Bottom - m.Top));

				// NinjaTrader also calls OnRender to test what is under the mouse. The fill is left out
				// then, so the bars and drawings inside the rectangle stay clickable.
				if (!IsInHitTest)
				{
					float opacity	= color.Opacity;
					color.Opacity	= Math.Max(0, Math.Min(100, FillOpacity)) / 100f;
					RenderTarget.FillRectangle(box, color);
					color.Opacity	= opacity;
				}
				RenderTarget.DrawRectangle(box, color, LineWidth);

				if (ShowArrows)
					DrawArrows(m, color);
				if (ShowEdgeTags)
					DrawEdgeTags(m, panel, color, text);
				DrawLabels(m, panel, color, text);
			}
			finally
			{
				RenderTarget.AntialiasMode = oldMode;
			}
		}

		private void PrepareBrush(DeviceBrush device, Brush brush)
		{
			if (!ReferenceEquals(device.Brush, brush))
				device.Brush = brush;
			device.RenderTarget = RenderTarget;
		}

		// Rebuilds the label texts only when the font or a measured value has changed.
		private void PrepareTexts(Measurement m)
		{
			SimpleFont font = LabelFont ?? new SimpleFont("Segoe UI", 12);

			if (textFormat == null || textFormat.IsDisposed || !Equals(formatFamily, font.Family) || formatSize != font.Size || formatBold != font.Bold || formatItalic != font.Italic)
			{
				ReleaseText();
				textFormat				= font.ToDirectWriteTextFormat();
				textFormat.WordWrapping	= SharpDX.DirectWrite.WordWrapping.NoWrap;
				formatFamily			= font.Family;
				formatSize				= font.Size;
				formatBold				= font.Bold;
				formatItalic			= font.Italic;
			}

			if (hasShown
				&& shown.StartPrice == m.StartPrice && shown.EndPrice == m.EndPrice
				&& shown.FirstTime == m.FirstTime && shown.LastTime == m.LastTime
				&& shown.BarCount == m.BarCount && shown.BarCountKnown == m.BarCountKnown
				&& shown.IsIntraday == m.IsIntraday && ReferenceEquals(shown.Master, m.Master)
				&& shownContracts == Contracts && shownBarCount == ShowBarCount)
				return;

			priceText.Set(PriceTitle(m), PriceDetail(m), textFormat);
			timeText.Set(TimeTitle(m), TimeDetail(m), textFormat);
			upperText.Set(m.Master.FormatPrice(Math.Max(m.StartPrice, m.EndPrice)), null, textFormat);
			lowerText.Set(m.Master.FormatPrice(Math.Min(m.StartPrice, m.EndPrice)), null, textFormat);
			firstText.Set(FormatTime(m.FirstTime, m), null, textFormat);
			lastText.Set(FormatTime(m.LastTime, m), null, textFormat);

			shown			= m;
			hasShown		= true;
			shownContracts	= Contracts;
			shownBarCount	= ShowBarCount;
		}

		// Arrows are skipped when the area is too small to draw them cleanly.
		private void DrawArrows(Measurement m, SharpDX.Direct2D1.Brush brush)
		{
			if (m.Bottom - m.Top >= ArrowHead * 2.5f)
			{
				float direction = m.EndY < m.StartY ? 1f : -1f;
				DrawLine(m.MidX, m.StartY, m.MidX, m.EndY, brush);
				DrawLine(m.MidX, m.EndY, m.MidX - ArrowHead, m.EndY + ArrowHead * direction, brush);
				DrawLine(m.MidX, m.EndY, m.MidX + ArrowHead, m.EndY + ArrowHead * direction, brush);
			}

			// Time always runs left to right.
			if (m.Right - m.Left >= ArrowHead * 2.5f)
			{
				DrawLine(m.Left, m.MidY, m.Right, m.MidY, brush);
				DrawLine(m.Right, m.MidY, m.Right - ArrowHead, m.MidY - ArrowHead, brush);
				DrawLine(m.Right, m.MidY, m.Right - ArrowHead, m.MidY + ArrowHead, brush);
			}
		}

		private void DrawLine(float x1, float y1, float x2, float y2, SharpDX.Direct2D1.Brush brush)
		{
			RenderTarget.DrawLine(new SharpDX.Vector2(x1, y1), new SharpDX.Vector2(x2, y2), brush, LineWidth);
		}

		private void DrawLabels(Measurement m, ChartPanel panel, SharpDX.Direct2D1.Brush back, SharpDX.Direct2D1.Brush text)
		{
			float left		= panel.X + 2;
			float top		= panel.Y + 2;
			float right		= panel.X + panel.W - 2;
			float bottom	= panel.Y + panel.H - 2;

			SharpDX.RectangleF	priceArea	= new SharpDX.RectangleF();
			bool				priceAbove	= m.IsUp;

			if (ShowPriceLabel)
			{
				float w = priceText.Width + LabelPadX * 2;
				float h = priceText.Height + LabelPadY * 2;

				// At the arrow's tip: above when measuring up, below when measuring down, flipped when there is no room.
				bool fitsAbove	= m.Top - h - LabelGap >= top;
				bool fitsBelow	= m.Bottom + h + LabelGap <= bottom;
				if (priceAbove && !fitsAbove && fitsBelow)
					priceAbove = false;
				else if (!priceAbove && !fitsBelow && fitsAbove)
					priceAbove = true;

				float x = Clamp(m.MidX - w / 2, left, right - w);
				float y = Clamp(priceAbove ? m.Top - h - LabelGap : m.Bottom + LabelGap, top, bottom - h);

				priceArea = new SharpDX.RectangleF(x, y, w, h);
				DrawLabel(priceText, priceArea, back, text);
			}

			if (ShowTimeLabel)
			{
				float w = timeText.Width + LabelPadX * 2;
				float h = timeText.Height + LabelPadY * 2;
				float x, y;

				// Next to the arrow's tip, then on the left side, then opposite the price label.
				if (m.Right + LabelGap + w <= right)
				{
					x = m.Right + LabelGap;
					y = m.MidY - h / 2;
				}
				else if (m.Left - LabelGap - w >= left)
				{
					x = m.Left - LabelGap - w;
					y = m.MidY - h / 2;
				}
				else
				{
					x = m.MidX - w / 2;
					y = priceAbove ? m.Bottom + LabelGap : m.Top - h - LabelGap;
				}

				x = Clamp(x, left, right - w);
				y = Clamp(y, top, bottom - h);

				SharpDX.RectangleF area = new SharpDX.RectangleF(x, y, w, h);
				if (ShowPriceLabel && Overlaps(area, priceArea))
				{
					float below	= priceArea.Bottom + 4;
					float above	= priceArea.Top - 4 - h;
					bool useBelow = priceAbove ? below + h <= bottom : above < top;
					area.Y = Clamp(useBelow ? below : above, top, bottom - h);
				}

				DrawLabel(timeText, area, back, text);
			}
		}

		private void DrawLabel(CachedText content, SharpDX.RectangleF area, SharpDX.Direct2D1.Brush back, SharpDX.Direct2D1.Brush text)
		{
			SharpDX.Direct2D1.RoundedRectangle shape = new SharpDX.Direct2D1.RoundedRectangle { Rect = area, RadiusX = 5, RadiusY = 5 };
			RenderTarget.FillRoundedRectangle(shape, back);
			RenderTarget.DrawTextLayout(new SharpDX.Vector2(area.X + LabelPadX, area.Y + LabelPadY), content.Layout, text);
			labelAreas.Add(area);
		}

		// Price tags along the right edge and time tags along the bottom edge. A drawing tool can't draw on the axes themselves.
		private void DrawEdgeTags(Measurement m, ChartPanel panel, SharpDX.Direct2D1.Brush back, SharpDX.Direct2D1.Brush text)
		{
			float right		= panel.X + panel.W;
			float bottom	= panel.Y + panel.H;

			float h		= upperText.Height + 2;
			float ya	= m.Top - h / 2;
			float yb	= m.Bottom - h / 2;
			Spread(ref ya, ref yb, h + 1);

			DrawTag(upperText, right - upperText.Width - 8, ya, back, text, panel);
			if (m.Ticks > 0)
				DrawTag(lowerText, right - lowerText.Width - 8, yb, back, text, panel);

			float wa	= firstText.Width + 8;
			float wb	= lastText.Width + 8;
			float xa	= m.Left - wa / 2;
			float xb	= m.Right - wb / 2;
			Spread(ref xa, ref xb, wa + 1);

			float y = bottom - firstText.Height - 2;
			DrawTag(firstText, xa, y, back, text, panel);
			if (m.Right > m.Left)
				DrawTag(lastText, xb, y, back, text, panel);
		}

		private void DrawTag(CachedText content, float x, float y, SharpDX.Direct2D1.Brush back, SharpDX.Direct2D1.Brush text, ChartPanel panel)
		{
			SharpDX.RectangleF area = new SharpDX.RectangleF(x, y, content.Width + 8, content.Height + 2);

			// Tags mark a position, so one that is scrolled out of view is hidden instead of moved.
			if (area.Right < panel.X || area.Left > panel.X + panel.W || area.Bottom < panel.Y || area.Top > panel.Y + panel.H)
				return;

			RenderTarget.FillRectangle(area, back);
			RenderTarget.DrawTextLayout(new SharpDX.Vector2(area.X + 4, area.Y + 1), content.Layout, text);
		}

		// Moves two tags apart evenly when they would overlap.
		private static void Spread(ref float a, ref float b, float minimum)
		{
			float missing = minimum - (b - a);
			if (missing <= 0)
				return;
			a -= missing / 2;
			b += missing / 2;
		}

		private static float Clamp(float value, float min, float max)
		{
			return Math.Max(min, Math.Min(max, value));
		}

		private static bool Overlaps(SharpDX.RectangleF a, SharpDX.RectangleF b)
		{
			return a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;
		}

		#endregion

		#region Text

		private static string PriceTitle(Measurement m)
		{
			string sign = m.Ticks == 0 ? string.Empty : m.IsUp ? "+" : "\u2212";
			return string.Format(CultureInfo.InvariantCulture, "{0}{1} tick{2}  \u00B7  {0}{3:0.00########} pts",
				sign, m.Ticks, m.Ticks == 1 ? string.Empty : "s", m.Points);
		}

		private string PriceDetail(Measurement m)
		{
			int		contracts	= Math.Max(1, Contracts);
			string	currency	= m.Master.Currency.ToString();
			string	amount		= m.Value.ToString("N2", CultureInfo.InvariantCulture);
			string	value		= currency == "UsDollar" ? "$" + amount : amount + " " + currency;
			return string.Format(CultureInfo.InvariantCulture, "{0}  ({1} contract{2})", value, contracts, contracts == 1 ? string.Empty : "s");
		}

		private string TimeTitle(Measurement m)
		{
			string duration = FormatDuration(m.LastTime - m.FirstTime, m.IsIntraday);
			if (!ShowBarCount || !m.BarCountKnown)
				return duration;
			return string.Format(CultureInfo.InvariantCulture, "{0}  \u00B7  {1} bar{2}", duration, m.BarCount, m.BarCount == 1 ? string.Empty : "s");
		}

		private static string TimeDetail(Measurement m)
		{
			return FormatTime(m.FirstTime, m) + " \u2192 " + FormatTime(m.LastTime, m);
		}

		// The date is added only when the measurement spans more than one day.
		private static string FormatTime(DateTime time, Measurement m)
		{
			string pattern = !m.IsIntraday ? "dd MMM yyyy" : m.FirstTime.Date == m.LastTime.Date ? "HH:mm:ss" : "dd MMM HH:mm:ss";
			return time.ToString(pattern, CultureInfo.InvariantCulture);
		}

		private static string FormatDuration(TimeSpan span, bool isIntraday)
		{
			int days = (int)span.TotalDays;
			if (!isIntraday)
				return days + (days == 1 ? " day" : " days");

			string result = string.Empty;
			if (days > 0)
				result += days + "d ";
			if (span.TotalHours >= 1)
				result += span.Hours + "h ";
			if (span.TotalMinutes >= 1)
				result += span.Minutes + "m ";
			return result + span.Seconds + "s";
		}

		#endregion

		#region Properties

		[Display(Order = 1)]
		public ChartAnchor StartAnchor { get; set; }

		[Display(Order = 2)]
		public ChartAnchor EndAnchor { get; set; }

		[Range(1, 100000)]
		[Display(Name = "Contracts", Description = "Number of contracts used for the currency value.", GroupName = "1. General", Order = 0)]
		public int Contracts { get; set; }

		[Display(Name = "Temporary", Description = "Remove the measurement on the next left-click on the chart. When off, it stays until you delete it.", GroupName = "1. General", Order = 1)]
		public bool Temporary { get; set; }

		[Display(Name = "Show price label", Description = "Ticks, points and currency value at the tip of the vertical arrow.", GroupName = "2. Visuals", Order = 0)]
		public bool ShowPriceLabel { get; set; }

		[Display(Name = "Show time label", Description = "Duration, start time and end time next to the horizontal arrow.", GroupName = "2. Visuals", Order = 1)]
		public bool ShowTimeLabel { get; set; }

		[Display(Name = "Show bar count", Description = "Adds the number of bars to the time label.", GroupName = "2. Visuals", Order = 2)]
		public bool ShowBarCount { get; set; }

		[Display(Name = "Show arrows", Description = "Vertical and horizontal arrows through the middle of the rectangle.", GroupName = "2. Visuals", Order = 3)]
		public bool ShowArrows { get; set; }

		[Display(Name = "Show edge tags", Description = "Price tags at the right edge and time tags at the bottom edge of the panel.", GroupName = "2. Visuals", Order = 4)]
		public bool ShowEdgeTags { get; set; }

		[XmlIgnore]
		[Display(Name = "Up color", Description = "Used when you measure from low to high.", GroupName = "2. Visuals", Order = 5)]
		public Brush UpBrush { get; set; }

		[Browsable(false)]
		public string UpBrushSerialize
		{
			get { return Serialize.BrushToString(UpBrush); }
			set { UpBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Down color", Description = "Used when you measure from high to low.", GroupName = "2. Visuals", Order = 6)]
		public Brush DownBrush { get; set; }

		[Browsable(false)]
		public string DownBrushSerialize
		{
			get { return Serialize.BrushToString(DownBrush); }
			set { DownBrush = Serialize.StringToBrush(value); }
		}

		[XmlIgnore]
		[Display(Name = "Label text color", Description = "Text color of the labels and edge tags.", GroupName = "2. Visuals", Order = 7)]
		public Brush LabelTextBrush { get; set; }

		[Browsable(false)]
		public string LabelTextBrushSerialize
		{
			get { return Serialize.BrushToString(LabelTextBrush); }
			set { LabelTextBrush = Serialize.StringToBrush(value); }
		}

		[Range(0, 100)]
		[Display(Name = "Fill opacity (%)", Description = "Opacity of the rectangle's fill. 0 is outline only.", GroupName = "2. Visuals", Order = 8)]
		public int FillOpacity { get; set; }

		[Range(0.5f, 10f)]
		[Display(Name = "Line width", Description = "Width of the rectangle's outline and the arrows, in pixels.", GroupName = "2. Visuals", Order = 9)]
		public float LineWidth { get; set; }

		[Display(Name = "Label font", Description = "Font of the labels and edge tags.", GroupName = "2. Visuals", Order = 10)]
		public SimpleFont LabelFont { get; set; }

		#endregion
	}
}