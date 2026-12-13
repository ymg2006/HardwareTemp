using System;

namespace AsciiChart.Sharp
{
    public class Options
    {
        int _axisLabelLeftMargin = 1;
        int _axisLabelRightMargin = 1;

        public int AxisLabelLeftMargin
        {
            get => _axisLabelLeftMargin;
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value), "Margin must be >= 0");
                _axisLabelLeftMargin = value;
            }
        }

        public int AxisLabelRightMargin
        {
            get => _axisLabelRightMargin;
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value), "Margin must be >= 0");
                _axisLabelRightMargin = value;
            }
        }

        public int? Height { get; set; }

        public char Fill { get; set; } = ' ';

        public string AxisLabelFormat { get; set; } = "0.00";

        /// <summary>Fixed Y-axis lower bound; used with StickyYRange for an envelope that only expands.</summary>
        public double? LowerBound { get; set; }

        /// <summary>Fixed Y-axis upper bound.</summary>
        public double? UpperBound { get; set; }

        public AnsiColor AxisColor { get; set; }

        public AnsiColor LabelColor { get; set; }

        public AnsiColor[]? SeriesColors { get; set; }
    }
}
