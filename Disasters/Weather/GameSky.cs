using UnityEngine;

namespace Disasters.Weather
{
    /// <summary>The game's own weather. Only read for now.</summary>
    internal static class GameSky
    {
        private static WeatherSystem _weather;

        internal static WeatherSystem Find() =>
            _weather ? _weather : _weather = Object.FindObjectOfType<WeatherSystem>();
    }
}
