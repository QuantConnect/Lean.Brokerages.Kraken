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
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using NUnit.Framework;
using QuantConnect.Brokerages;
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

        private static readonly FieldInfo _orderProviderField = typeof(KrakenBrokerage)
            .GetField("_orderProvider", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo _rateLimiterField = typeof(KrakenBrokerage)
            .GetField("_rateLimiter", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo _symbolRateLimitsField = typeof(KrakenBrokerageRateLimits)
            .GetField("_transactionRateLimitsPerSymbol", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo _utcNowField = typeof(KrakenBrokerage)
            .GetField("_utcNow", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo _rateLimitCounterField = typeof(DecayingRateLimit)
            .GetField("_counter", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly PropertyInfo _webSocketProperty = typeof(BaseWebsocketsBrokerage)
            .GetProperty("WebSocket", BindingFlags.NonPublic | BindingFlags.Instance);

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

        [Test]
        public void DayOrderPastItsMidnightUtcIsNotSent()
        {
            // yesterday's day order, as when the rate limit wait runs past midnight
            var order = new LimitOrder(_btcusd, 1m, 30000m, DateTime.UtcNow.AddDays(-1), properties: _dayProperties);
            using var rateLimiter = new KrakenBrokerageRateLimits("Starter");
            var socket = new RecordingWebSocket();
            var brokerage = CreatePlacingBrokerage(rateLimiter, socket);
            var messages = new List<BrokerageMessageEvent>();
            brokerage.Message += (_, message) => messages.Add(message);

            Assert.IsFalse(brokerage.PlaceOrder(order));
            Assert.That(messages, Has.Exactly(1).Matches<BrokerageMessageEvent>(m => m.Code == "DayOrderExpired"));
            Assert.IsEmpty(socket.Sent);
            Assert.IsEmpty(brokerage.CachedOrderIDs);
            Assert.IsEmpty((IDictionary)_symbolRateLimitsField.GetValue(rateLimiter), "the unsent order used a transaction");
        }

        [Test]
        public void DayOrderWithTimeLeftIsSent()
        {
            Assume.That(DateTime.UtcNow.Date.AddDays(1) - DateTime.UtcNow, Is.GreaterThan(TimeSpan.FromMinutes(1)));
            var order = new LimitOrder(_btcusd, 1m, 30000m, DateTime.UtcNow, properties: _dayProperties);
            using var rateLimiter = new KrakenBrokerageRateLimits("Starter");
            var socket = new RecordingWebSocket();
            var brokerage = CreatePlacingBrokerage(rateLimiter, socket);

            Assert.IsTrue(brokerage.PlaceOrder(order));
            Assert.AreEqual(1, socket.Sent.Count);
            Assert.That(socket.Sent[0], Does.Contain("\"timeinforce\":\"GTD\""));
            Assert.AreEqual(1, brokerage.CachedOrderIDs.Count);
        }

        [Test]
        public void DayOrderExpiringDuringRateLimitWaitIsNotSent()
        {
            // 7 seconds before midnight UTC, so the order passes the first check with 2 seconds to its cutoff
            var start = new DateTime(2026, 11, 30, 23, 59, 53, DateTimeKind.Utc);
            var clock = Stopwatch.StartNew();
            var order = new LimitOrder(_btcusd, 1m, 30000m, start, properties: _dayProperties);
            // a transaction frees up every 5 seconds, after the cutoff
            using var rateLimiter = new KrakenBrokerageRateLimits("Starter", timerInterval: 5000);
            while (rateLimiter.AddOrderRateLimitWaitToProceed(_btcusd, 0)) { }
            var symbolRateLimit = ((IDictionary)_symbolRateLimitsField.GetValue(rateLimiter))[_btcusd];
            var usedTransactions = _rateLimitCounterField.GetValue(symbolRateLimit);
            var socket = new RecordingWebSocket();
            var brokerage = CreatePlacingBrokerage(rateLimiter, socket);
            _utcNowField.SetValue(brokerage, new Func<DateTime>(() => start + clock.Elapsed));
            var messages = new List<BrokerageMessageEvent>();
            brokerage.Message += (_, message) => messages.Add(message);

            Assert.IsFalse(brokerage.PlaceOrder(order));
            Assert.That(messages, Has.Exactly(1).Matches<BrokerageMessageEvent>(m => m.Code == "DayOrderExpired"));
            Assert.IsEmpty(socket.Sent);
            Assert.IsEmpty(brokerage.CachedOrderIDs);
            Assert.AreEqual(usedTransactions, _rateLimitCounterField.GetValue(symbolRateLimit), "the unsent order used a transaction");
        }

        private static KrakenBrokerage CreatePlacingBrokerage(KrakenBrokerageRateLimits rateLimiter, IWebSocket socket)
        {
            var brokerage = new KrakenBrokerage { CachedOrderIDs = new() };
            _securityProviderField.SetValue(brokerage, new SecurityProvider());
            _orderProviderField.SetValue(brokerage, new OrderProvider());
            _rateLimiterField.SetValue(brokerage, rateLimiter);
            _webSocketProperty.SetValue(brokerage, socket);
            return brokerage;
        }

        private static IDictionary<string, object> CreateKrakenOrder(Order order)
        {
            var brokerage = new KrakenBrokerage();
            _securityProviderField.SetValue(brokerage, new SecurityProvider());
            return (IDictionary<string, object>)_createKrakenOrder.Invoke(brokerage, new object[] { order, 1 });
        }

        private class RecordingWebSocket : IWebSocket
        {
            public List<string> Sent { get; } = new();
            public bool IsOpen => true;
            public event EventHandler<WebSocketMessage> Message;
            public event EventHandler<WebSocketError> Error;
            public event EventHandler Open;
            public event EventHandler<WebSocketCloseData> Closed;
            public void Initialize(string url, string sessionToken = null) { }
            public void Send(string data) => Sent.Add(data);
            public void Connect() { }
            public void Close() { }
        }
    }
}
