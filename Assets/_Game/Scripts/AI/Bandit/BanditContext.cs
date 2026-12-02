using System;
using System.Collections.Generic;
using System.Linq;
using Fulfilment.Simulation;

namespace Fulfilment.AI.Bandit
{
    /// <summary>
    /// What the learning agent sees when an order arrives: eleven numbers, each scaled to 0–1. They cover the state
    /// the brief asks for (stock level, demand context, shipping cost, delay and split information).
    /// </summary>
    public static class BanditContext
    {
        public const double QueueScaleMinutes = 120.0;
        public const double DemandScalePerHour = 40.0;
        public const double CostScaleTl = 150.0;
        public const double SlackScaleMinutes = 480.0;
        public const double UnitScale = 10.0;

        public static readonly string[] Names =
        {
            "ekspres",            // order priority
            "stok örtüsü",        // nearest center: lowest on-hand / safety stock over the order's SKUs (0–2 → 0–1)
            "en yakın yeter",     // nearest center can ship the whole order
            "yakın kuyruk",       // nearest center's picking backlog
            "ağ kuyruğu",         // mean backlog over all centers
            "talep hızı",         // orders that arrived in the last hour
            "en ucuz kargo",      // cheapest candidate's shipping cost
            "kargo farkı",        // (most expensive − cheapest) / most expensive
            "süre payı",          // largest slack to the promise among candidates
            "split gerekli",      // no candidate ships everything from one center
            "adet"                // units in the order
        };

        public static int Count => Names.Length;

        private static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <param name="ordersLastHour">Orders that arrived in the 60 minutes before this one (the policy keeps the count).</param>
        public static double[] Features(DecisionContext context, int ordersLastHour)
        {
            Order order = context.Order;
            int centers = context.World.Centers.Count;
            int nearest = Enumerable.Range(0, centers).OrderBy(c => context.Costs.DistanceKm(c, order.RegionId)).First();

            double cover = double.MaxValue;
            foreach (OrderLine line in order.Lines)
            {
                double safety = Math.Max(1.0, context.Costs.SafetyStock(nearest, line.SkuId));
                cover = Math.Min(cover, (context.Inventory.OnHand(nearest, line.SkuId) - line.Quantity) / safety);
            }
            if (cover == double.MaxValue) cover = 2.0;

            double meanBacklog = Enumerable.Range(0, centers).Average(c => context.Queues.Backlog(c, context.Tick));
            List<double> costs = context.Evaluations.Select(e => e.ShippingCost).ToList();
            double minCost = costs.Count > 0 ? costs.Min() : 0;
            double maxCost = costs.Count > 0 ? costs.Max() : 0;
            double bestSlack = context.Evaluations.Count > 0 ? context.Evaluations.Max(e => e.SlackMinutes) : 0;
            bool singleShipsAll = context.Candidates.Any(p => p.Kind == PlanKind.SingleCenter && !p.HasLostUnits);

            return new[]
            {
                order.Priority == OrderPriority.Express ? 1.0 : 0.0,
                Clamp01(cover / 2.0),
                context.Inventory.CanFulfilAll(nearest, order.Lines) ? 1.0 : 0.0,
                Clamp01(context.Queues.Backlog(nearest, context.Tick) / QueueScaleMinutes),
                Clamp01(meanBacklog / QueueScaleMinutes),
                Clamp01(ordersLastHour / DemandScalePerHour),
                Clamp01(minCost / CostScaleTl),
                maxCost > 0 ? Clamp01((maxCost - minCost) / maxCost) : 0.0,
                Clamp01(bestSlack / SlackScaleMinutes),
                singleShipsAll ? 0.0 : 1.0,
                Clamp01(order.TotalUnits / UnitScale)
            };
        }

        /// <summary>Margin of the whole order if every unit shipped; it does not depend on the decision.</summary>
        public static double FullMargin(DecisionContext context) =>
            context.Order.Lines.Sum(l => context.World.Skus[l.SkuId].Margin * l.Quantity);
    }
}
