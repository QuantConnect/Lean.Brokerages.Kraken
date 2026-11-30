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
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using QuantConnect.Brokerages.Kraken;
using QuantConnect.Orders;
using QuantConnect.Securities;
using QuantConnect.Tests.Brokerages;

namespace QuantConnect.Tests.Brokerages.Kraken
{
    [TestFixture]
    public class KrakenBrokerageMessagingTests
    {
        private static readonly Symbol _btcusd = Symbol.Create("BTCUSD", SecurityType.Crypto, Market.Kraken);

        private static readonly MethodInfo _createKrakenOrder = typeof(KrakenBrokerage)
            .GetMethod("CreateKrakenOrder", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo _securityProviderField = typeof(KrakenBrokerage)
            .GetField("_securityProvider", BindingFlags.NonPublic | BindingFlags.Instance);

        [TestCase(1, null)]
        [TestCase(2, "2")]
        [TestCase(3, "3")]
        [TestCase(4, "4")]
        [TestCase(5, "5")]
        [TestCase(7, "7")]
        public void AddOrderSendsLeverageAsWholeNumber(int leverage, string expectedLeverage)
        {
            Assert.AreEqual(expectedLeverage, GetAddOrderLeverage(leverage));
        }

        [TestCase("2.5", "2.5")]
        [TestCase("1.0000004", "1.0000004")]
        [TestCase("2.9999999", "2.9999999")]
        public void AddOrderSendsFractionalLeverageAsSet(string leverage, string expectedLeverage)
        {
            var actualLeverage = GetAddOrderLeverage(decimal.Parse(leverage, CultureInfo.InvariantCulture));

            // the 1 / leverage round trip can leave a residue far below the precision the leverage was set with
            Assert.IsNotNull(actualLeverage);
            Assert.AreEqual(decimal.Parse(expectedLeverage, CultureInfo.InvariantCulture),
                Math.Round(decimal.Parse(actualLeverage, CultureInfo.InvariantCulture), 20));
        }

        private static string GetAddOrderLeverage(decimal leverage)
        {
            var securityProvider = new SecurityProvider();
            var security = securityProvider.GetSecurity(_btcusd);
            security.BuyingPowerModel = new SecurityMarginModel(leverage);
            securityProvider[_btcusd] = security;

            var brokerage = new KrakenBrokerage();
            _securityProviderField.SetValue(brokerage, securityProvider);

            var order = new MarketOrder(_btcusd, -1m, new DateTime(2026, 11, 28, 7, 56, 0, DateTimeKind.Utc));
            var parameters = (IDictionary<string, object>)_createKrakenOrder.Invoke(brokerage, new object[] { order, 1 });

            parameters.TryGetValue("leverage", out var actualLeverage);
            return (string)actualLeverage;
        }
    }
}
