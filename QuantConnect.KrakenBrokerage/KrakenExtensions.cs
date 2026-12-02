/*
 * QUANTCONNECT.COM - Democratizing Finance, Empowering Individuals.
 * Lean Algorithmic Trading Engine v2.0. Copyright 2014 QuantConnect Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
*/

using System;

namespace QuantConnect.Brokerages.Kraken
{
    /// <summary>
    /// Provides extension methods
    /// </summary>
    public static class KrakenExtensions
    {
        /// <summary>
        /// Converts the date time to its unix time in whole seconds as a string, the form Kraken reads a time in
        /// </summary>
        /// <param name="time">The UTC time to convert</param>
        /// <returns>The unix time stamp in seconds</returns>
        public static string ToUnixTimeStampString(this DateTime time)
        {
            return Time.DateTimeToUnixTimeStamp(time).ConvertInvariant<long>().ToStringInvariant();
        }
    }
}
