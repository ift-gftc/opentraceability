using OpenTraceability.GDST.Events;
using OpenTraceability.GDST.MasterData;
using OpenTraceability.Interfaces;
using OpenTraceability.Models.Events;

namespace OpenTraceability.GDST
{
    public enum GDSTEventProfile
    {
        Unknown = 0,
        Fishing,
        /// <summary>
        /// GDST 2.0 immature harvest: a <see cref="Events.GDSTTransformationEvent"/> at the hatchery whose
        /// output product is classified <c>developing</c> (eggs, larvae, fry, juveniles, smolt). Not an ObjectEvent.
        /// </summary>
        ImmatureHarvest,
        Aggregation,
        Disaggregation,
        Shipping,
        TransshipmentShipping,
        Receiving,
        TransshipmentReceiving,
        Landing,
        Commingling,
        SeafoodProcessing,
        OnVesselProcessing,
        FeedProcessing,
        MatureHarvest,
        Decommission,
        LandBasedReceiving,
        LandBasedShipping,
        Processing
    }

    public static class GDSTEventProfileResolver
    {
        public static GDSTEventProfile Resolve(IEvent evt, EPCISBaseDocument doc)
        {
            if (evt is GDSTCommissionEvent)
            {
                if (HasProductClassification(evt, doc, "wildCaught"))
                {
                    return GDSTEventProfile.Fishing;
                }

                return GDSTEventProfile.Unknown;
            }

            if (evt is GDSTAggregationEvent)
            {
                return GDSTEventProfile.Aggregation;
            }

            if (evt is GDSTDisaggregationEvent)
            {
                return GDSTEventProfile.Disaggregation;
            }

            if (evt is GDSTShippingEvent)
            {
                string? source = GetLocationClassification(doc, evt.SourceList);
                string? destination = GetLocationClassification(doc, evt.DestinationList);

                if (IsClassification(source, "vessel") && IsClassification(destination, "vessel"))
                {
                    return GDSTEventProfile.TransshipmentShipping;
                }
                else if (IsClassification(source, "land facility") && IsClassification(destination, "land facility"))
                {
                    return GDSTEventProfile.LandBasedShipping;
                }

                return GDSTEventProfile.Shipping;
            }

            if (evt is GDSTReceivingEvent)
            {
                string? source = GetLocationClassification(doc, evt.SourceList);
                string? destination = GetLocationClassification(doc, evt.DestinationList);

                if (IsClassification(source, "vessel") && IsClassification(destination, "vessel"))
                {
                    return GDSTEventProfile.TransshipmentReceiving;
                }

                if (IsClassification(source, "vessel") && IsClassification(destination, "land facility"))
                {
                    return GDSTEventProfile.Landing;
                }
                else if (IsClassification(source, "land facility") && IsClassification(destination, "land facility"))
                {
                    return GDSTEventProfile.LandBasedReceiving;
                }

                return GDSTEventProfile.Receiving;
            }

            if (evt is GDSTTransformationEvent)
            {
                string? bizLocationClassification = GetLocationClassification(doc, evt.Location?.GLN?.ToString());
                if (IsClassification(bizLocationClassification, "vessel"))
                {
                    return GDSTEventProfile.OnVesselProcessing;
                }

                if (HasProductClassification(evt, doc, "feed", EventProductType.Output))
                {
                    return GDSTEventProfile.FeedProcessing;
                }

                // Immature harvest: feed, developing and mature are all output-classified aquaculture
                // profiles and take precedence over the same-GTIN commingling rule below.
                if (HasProductClassification(evt, doc, "developing", EventProductType.Output))
                {
                    return GDSTEventProfile.ImmatureHarvest;
                }

                if (HasProductClassification(evt, doc, "mature", EventProductType.Output))
                {
                    return GDSTEventProfile.MatureHarvest;
                }

                if (InputsAndOutputsHaveSameGTIN(evt))
                {
                    return GDSTEventProfile.Commingling;
                }

                // we have to be able to differentiate between a seafood processing event and something like a mature harvesting event
                else if (HasProductClassification(evt, doc, "seafood", EventProductType.Output) && HasProductClassification(evt, doc, "processed", EventProductType.Output))
                {
                    return GDSTEventProfile.SeafoodProcessing;
                }

                return GDSTEventProfile.Processing;
            }

            if (evt is GDSTDecommissionEvent)
            {
                return GDSTEventProfile.Decommission;
            }

            return GDSTEventProfile.Unknown;
        }

        private static bool HasProductClassification(IEvent evt, EPCISBaseDocument doc, string classification, params EventProductType[] productTypes)
        {
            foreach (var product in evt.Products)
            {
                if (product.EPC?.GTIN is null)
                {
                    continue;
                }

                if (productTypes.Length > 0 && !productTypes.Contains(product.Type))
                {
                    continue;
                }

                GDSTTradeItem? tradeItem = doc.GetMasterData<GDSTTradeItem>(product.EPC.GTIN.ToString());
                if (tradeItem?.ProductClassification?.Any(c => IsClassification(c.Value, classification)) == true)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool InputsAndOutputsHaveSameGTIN(IEvent evt)
        {
            var inputGTINs = evt.Products
                .Where(p => p.Type == EventProductType.Input && p.EPC?.GTIN is not null)
                .Select(p => p.EPC.GTIN!.ToString().ToLowerInvariant())
                .Distinct()
                .OrderBy(p => p)
                .ToList();

            var outputGTINs = evt.Products
                .Where(p => p.Type == EventProductType.Output && p.EPC?.GTIN is not null)
                .Select(p => p.EPC.GTIN!.ToString().ToLowerInvariant())
                .Distinct()
                .OrderBy(p => p)
                .ToList();

            return inputGTINs.Count > 0 && inputGTINs.SequenceEqual(outputGTINs);
        }

        private static string? GetLocationClassification(EPCISBaseDocument doc, List<EventSource> sources)
        {
            var location = sources.FirstOrDefault(s => s.ParsedType == EventSourceType.Location);
            return GetLocationClassification(doc, location?.Value);
        }

        private static string? GetLocationClassification(EPCISBaseDocument doc, List<EventDestination> destinations)
        {
            var location = destinations.FirstOrDefault(d => d.ParsedType == EventDestinationType.Location);
            return GetLocationClassification(doc, location?.Value);
        }

        private static string? GetLocationClassification(EPCISBaseDocument doc, string? locationID)
        {
            if (string.IsNullOrWhiteSpace(locationID))
            {
                return null;
            }

            GDSTLocation? location = doc.GetMasterData<GDSTLocation>(locationID!);
            return location?.LocationClassification?.FirstOrDefault()?.Value;
        }

        private static bool IsClassification(string? value, string expected)
        {
            return Normalize(value) == Normalize(expected);
        }

        private static string Normalize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            return new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }
    }
}
