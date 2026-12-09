using System;
using System.Collections.Generic;
using UnityEngine;
using System.Globalization;
#if USE_FIREBASE
using Firebase.Analytics; 
#if USE_FIREBASE && USE_REMOTE_CONFIG
#endif
#endif


public class FinzCustomEventsManager : MonoBehaviour
{
    public static FinzCustomEventsManager Instance;
    // Property to access the instance
    public static FinzCustomEventsManager instance
    {
        get
        {
            if (Instance == null)
            {
                Debug.LogError("FinzCustomEventsManager instance is null. Make sure the instance is initialized before accessing it.");
            }

            return Instance;
        }
    }

    private void Awake()
    {
        // Instance was never assigned anywhere, so the Taichi / ROAS events never fired and every
        // paid impression logged an error from the property above.
        if (Instance != null && Instance != this) return;
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void updateCustomEvents(double _rev)
    {
        Taichi1Event(_rev);
        Taichi2Event(_rev);
    }

    #region Taichi 1 Event

    [SerializeField] private List<double> revenueThresholds = new() { 0.10, 0.05 };

// Enable or disable ROAS experiment logic
    private void Taichi1Event(double _rev)
    {
        foreach (double threshold in revenueThresholds)
        {
            AccumulateAndFireRevenueMilestone(threshold, _rev);
        }
    }

    private void AccumulateAndFireRevenueMilestone(double threshold, double revenue)
    {
#if USE_FIREBASE
        string prefKey = "revenue_add_" + threshold.ToString("0.####", CultureInfo.InvariantCulture);

        // Retrieve existing revenue from PlayerPrefs
        if (!double.TryParse(PlayerPrefs.GetString(prefKey, "0"), NumberStyles.Float, CultureInfo.InvariantCulture,
                out double customRevenue))
        {
            customRevenue = 0.0;
        }

        double currentAccumulatedRevenue = customRevenue + revenue;

        // Custom ROAS experimental event
        if (currentAccumulatedRevenue >= threshold)
        {
            var roasParameters = new[]
            {
                new Parameter(FirebaseAnalytics.ParameterValue, currentAccumulatedRevenue),
                new Parameter(FirebaseAnalytics.ParameterCurrency, "USD")
            };
            FirebaseAnalytics.LogEvent($"c_ad_impression_{Mathf.RoundToInt((float)(threshold * 100))}", roasParameters);

            // Reset the revenue after firing the ROAS event
            currentAccumulatedRevenue = 0.0;
        }

        PlayerPrefs.SetString(prefKey, currentAccumulatedRevenue.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
#endif
    }

    private void setAdValue(string str, string val)
    {
        PlayerPrefs.SetString("tROAS" + str, val); // Saving Troas values
    }

    private string getAdValue(string str)
    {
        return PlayerPrefs.GetString("tROAS" + str, "0"); // Getting Troas values
    }

    #endregion
    
    #region Taichi 2 Event

    [Serializable]
    public class AdCountMilestone
    {
        public int adCount;
        public string eventName;
    }

    private const string PREF_TROAS_CACHE = "TroasCache";
    private const string PREF_AD_COUNT = "AdCount";

    [Tooltip(
        "Ad-count milestones, in the order they were authored. All share one running ad-count/revenue accumulator, which resets once the highest adCount here is reached. Add/remove entries here — no code change needed.")]
    [SerializeField]
    private List<AdCountMilestone> adCountMilestones = new()
    {
        new AdCountMilestone { adCount = 10, eventName = "TenAdsShown" },
        new AdCountMilestone { adCount = 14, eventName = "FourteenAdsShown" },
        new AdCountMilestone { adCount = 15, eventName = "FifteenAdsShown" },
        new AdCountMilestone { adCount = 18, eventName = "EighteenAdsShown" },
        new AdCountMilestone { adCount = 20, eventName = "TwentyAdsShown" },
        new AdCountMilestone { adCount = 22, eventName = "TwentyTwoAdsShown" },
    };

    private void Taichi2Event(double impressionRevenue)
    {
#if USE_FIREBASE
        float previousTroasCache = PlayerPrefs.GetFloat(PREF_TROAS_CACHE, 0f);
        int previousAdCount = PlayerPrefs.GetInt(PREF_AD_COUNT, 0);

        float currentTroasCache = previousTroasCache + (float)impressionRevenue;
        int currentAdCount = previousAdCount + 1;

        // Fire event if a milestone is reached
        foreach (AdCountMilestone milestone in adCountMilestones)
        {
            if (currentAdCount == milestone.adCount)
            {
                LogTroasFirebaseAdRevenueEvent(currentTroasCache, milestone.eventName);
                break; // Only fire once per impression
            }
        }

        // Reset once the highest configured milestone is reached
        int resetAt = GetMaxAdCountThreshold();
        if (resetAt > 0 && currentAdCount >= resetAt)
        {
            PlayerPrefs.SetFloat(PREF_TROAS_CACHE, 0f);
            PlayerPrefs.SetInt(PREF_AD_COUNT, 0);
        }
        else
        {
            PlayerPrefs.SetFloat(PREF_TROAS_CACHE, currentTroasCache);
            PlayerPrefs.SetInt(PREF_AD_COUNT, currentAdCount);
        }

        PlayerPrefs.Save();
#endif
    }

    private int GetMaxAdCountThreshold()
    {
#if USE_FIREBASE
        int max = 0;
        foreach (AdCountMilestone milestone in adCountMilestones)
        {
            if (milestone.adCount > max) max = milestone.adCount;
        }

        return max;
#endif
        return 0;
    }


    private void LogTroasFirebaseAdRevenueEvent(float totalRevenue, string eventName)
    {
#if USE_FIREBASE
        Parameter[] parameters =
        {
            new Parameter(FirebaseAnalytics.ParameterValue, totalRevenue),
            new Parameter(FirebaseAnalytics.ParameterCurrency, "USD")
        };

        FirebaseAnalytics.LogEvent(eventName, parameters);

        Debug.Log($"[AdAggregator] Fired '{eventName}' with revenue: {totalRevenue}");
#endif
    }

    #endregion
}
