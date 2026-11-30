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
using System.Reflection;
using NUnit.Framework;
using QuantConnect.Brokerages.Kraken;
using QuantConnect.Orders;
using QuantConnect.Tests.Brokerages;

namespace QuantConnect.Tests.Brokerages.Kraken
{
    [TestFixture]
    public class KrakenBrokerageTimeInForceTests
    {
        private static readonly Symbol _btcusd = Symbol.Create("BTCUSD", SecurityType.Crypto, Market.Kraken);

        private static readonly MethodInfo _createKrakenOrder = typeof(KrakenBrokerage)
            .GetMethod("CreateKrakenOrder", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo _securityProviderField = typeof(KrakenBrokerage)
            .GetField("_securityProvider", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly OrderProperties _dayProperties = new() { TimeInForce = TimeInForce.Day };

        private static readonly DateTime _orderTime = new(2026, 11, 30, 13, 50, 7, DateTimeKind.Utc);

        // 2026-12-01 00:00:00 UTC, sent as a string as Kraken documents expiretm
        private const string NextMidnightUtc = "1796083200";

        private static IEnumerable<TestCaseData> RestingDayOrders()
        {
            yield return new TestCaseData(new LimitOrder(_btcusd, 1m, 30000m, _orderTime, properties: _dayProperties)).SetName("DayLimitOrder");
            yield return new TestCaseData(new StopMarketOrder(_btcusd, 1m, 70000m, _orderTime, properties: _dayProperties)).SetName("DayStopMarketOrder");
            yield return new TestCaseData(new StopLimitOrder(_btcusd, 1m, 70000m, 70100m, _orderTime, properties: _dayProperties)).SetName("DayStopLimitOrder");
            yield return new TestCaseData(new LimitIfTouchedOrder(_btcusd, 1m, 30000m, 29900m, _orderTime, properties: _dayProperties)).SetName("DayLimitIfTouchedOrder");
        }

        [TestCaseSource(nameof(RestingDayOrders))]
        public void DayOrderExpiresAtNextMidnightUtc(Order order)
        {
            var parameters = CreateKrakenOrder(order);

            Assert.AreEqual("GTD", parameters["timeinforce"]);
            Assert.AreEqual(NextMidnightUtc, parameters["expiretm"]);
        }

        [Test]
        public void DayOrderPlacedJustBeforeMidnightExpiresAtThatMidnight()
        {
            var order = new LimitOrder(_btcusd, 1m, 30000m, new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc), properties: _dayProperties);

            var parameters = CreateKrakenOrder(order);

            Assert.AreEqual(NextMidnightUtc, parameters["expiretm"]);
        }

        [Test]
        public void DayMarketOrderKeepsDefaultTimeInForce()
        {
            var order = new MarketOrder(_btcusd, 1m, _orderTime, properties: _dayProperties);

            var parameters = CreateKrakenOrder(order);

            Assert.IsFalse(parameters.ContainsKey("timeinforce"));
            Assert.IsFalse(parameters.ContainsKey("expiretm"));
        }

        [Test]
        public void GoodTilCanceledOrderIsUnchanged()
        {
            var order = new LimitOrder(_btcusd, 1m, 30000m, _orderTime, properties: new OrderProperties { TimeInForce = TimeInForce.GoodTilCanceled });

            var parameters = CreateKrakenOrder(order);

            Assert.AreEqual("GTC", parameters["timeinforce"]);
            Assert.IsFalse(parameters.ContainsKey("expiretm"));
        }

        [Test]
        public void GoodTilDateOrderIsUnchanged()
        {
            var expiry = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
            var order = new LimitOrder(_btcusd, 1m, 30000m, _orderTime, properties: new OrderProperties { TimeInForce = TimeInForce.GoodTilDate(expiry) });

            var parameters = CreateKrakenOrder(order);

            Assert.AreEqual("GTD", parameters["timeinforce"]);
            Assert.AreEqual("1796472000", parameters["expiretm"]);
        }

        private static IDictionary<string, object> CreateKrakenOrder(Order order)
        {
            var brokerage = new KrakenBrokerage();
            _securityProviderField.SetValue(brokerage, new SecurityProvider());
            return (IDictionary<string, object>)_createKrakenOrder.Invoke(brokerage, new object[] { order, 1 });
        }
    }
}
