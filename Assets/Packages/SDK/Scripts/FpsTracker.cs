using System.Globalization;
using System.Text;

// ReSharper disable FieldCanBeMadeReadOnly.Local

namespace SDK
{
	public class FpsTracker
	{
		private const int MaxJsonLength = 100;

		private static int[] _thresholds = { 50, 40, 30, 20 };

		private float[] _secondsBelow = new float[_thresholds.Length];

		private int _frames;
		private float _elapsed;
		private float _maxFps;

		/// doubles as total_time: unscaledDeltaTime only accumulates while the app runs
		public float Elapsed => _elapsed;

		public void Tick(float unscaledDeltaTime)
		{
			if (unscaledDeltaTime <= 0f)
				return;

			float fps = 1f / unscaledDeltaTime;

			_frames++;
			_elapsed += unscaledDeltaTime;

			if (fps > _maxFps)
				_maxFps = fps;

			// cumulative, not bucketed: a frame under 20 also counts under 30, 40 and 50
			for (int i = 0; i < _thresholds.Length; i++)
			{
				if (fps < _thresholds[i])
					_secondsBelow[i] += unscaledDeltaTime;
			}
		}

		public void Reset()
		{
			_frames = 0;
			_elapsed = 0f;
			_maxFps = 0f;

			for (int i = 0; i < _secondsBelow.Length; i++)
			{
				_secondsBelow[i] = 0f;
			}
		}

		public string BuildJson()
		{
			float mean = _elapsed > 0f ? _frames / _elapsed : 0f;

			string json = Build("0.##");

			// the parameter is capped at 100 chars; shed decimals rather than send
			// a truncated string that will not parse
			if (json.Length > MaxJsonLength)
				json = Build("0");

			return json;

			string Build(string secondsFormat)
			{
				StringBuilder builder = new StringBuilder(MaxJsonLength);

				builder.Append("{\"mean\":\"").Append(Num(mean, "0.#"));
				builder.Append("\",\"max\":\"").Append(Num(_maxFps, "0.#"));

				for (int i = 0; i < _thresholds.Length; i++)
				{
					builder.Append("\",\"").Append(_thresholds[i]).Append("_b\":\"")
						.Append(Num(_secondsBelow[i], secondsFormat));
				}

				return builder.Append("\"}").ToString();
			}
		}

		private static string Num(float value, string format)
		{
			return value.ToString(format, CultureInfo.InvariantCulture);
		}
	}
}