using System;
using System.Collections;
using System.Collections.Generic;
#if USE_FIREBASE
using Firebase.Analytics;

#endif
using UnityEngine;
using UnityEngine.Events;
#if USE_APPSFLYER || USE_APPSFLYER_6_15
using AppsFlyerSDK;
#endif

public class FinzSessionAnalyticsManager : MonoBehaviour
{
    public enum SessionThreshold
    {
        Session_1_Minutes,
        Session_2_Minutes,
        Session_3_Minutes,
        Session_4_Minutes,
        Session_5_Minutes,
        Session_10_Minutes,
        Session_15_Minutes,
        Session_20_Minutes
    }

   [SerializeField] private bool for1minutes = false;
   public delegate void on1minute();
   public static event on1minute on1minuteMethod;

   [SerializeField] private bool for2minutes = false;
   public delegate void on2minute();
   public static event on2minute on2minuteMethod;

   [SerializeField] private bool for3minutes = false;
   public delegate void on3minute();
  public static event on3minute on3minuteMethod;

     [SerializeField] private bool for4minutes = false;
public delegate void on4minute();
  public static event on4minute on4minuteMethod;

 [SerializeField] private bool for5minutes = false;
 public delegate void on5minute();
 public static event on5minute on5minuteMethod;

 [SerializeField] private bool for10minutes = false;
     public delegate void on10minute();
     public static event on10minute on10minuteMethod;

     [SerializeField] private bool for15inutes = false;
  public delegate void on15minute();
   public static event on15minute on15minuteMethod;

  [SerializeField] private bool for20inutes = false;
   public delegate void on20minute();
  public static event on20minute on20minuteMethod;

  [HideInInspector] public int currentMinutes;

    public static FinzSessionAnalyticsManager Instance = null;

    private void Awake()
    {
        Instance = this;
    }

    private IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(0.5f);
        currentMinutes = 0;
        if (FinzAnalysisManager.instance)
        {
            for (int i = 0; i < 1201; i++)
            {
                yield return new WaitForSecondsRealtime(1);

                if (i == 60 && for1minutes)
                {
                    SendAnalytics(SessionThreshold.Session_1_Minutes.ToString());
                    currentMinutes = 1;
                    if (on1minuteMethod != null)
                    {
                        on1minuteMethod();
                    }
                }
                else if (i == 120 && for2minutes)
                {
                    SendAnalytics(SessionThreshold.Session_2_Minutes.ToString());
                    currentMinutes = 2;
                    if (on2minuteMethod != null)
                    {
                        on2minuteMethod();
                    }
                }
                else if (i == 180 && for3minutes)
                {
                    SendAnalytics(SessionThreshold.Session_3_Minutes.ToString());
                    currentMinutes = 3;
                    if (on3minuteMethod != null)
                    {
                        on3minuteMethod();
                    }
                }
                else if (i == 240 && for4minutes)
                {
                    SendAnalytics(SessionThreshold.Session_4_Minutes.ToString());
                    currentMinutes = 4;
                    if (on4minuteMethod != null)
                    {
                        on4minuteMethod();
                    }
                }
                else if (i == 300 && for5minutes)
                {
                    SendAnalytics(SessionThreshold.Session_5_Minutes.ToString());
                    currentMinutes = 5;
                    if (on5minuteMethod != null)
                    {
                        on5minuteMethod();
                    }
                }
                else if (i == 600 && for10minutes)
                {
                    SendAnalytics(SessionThreshold.Session_10_Minutes.ToString());
                    currentMinutes = 10;
                    if (on10minuteMethod != null)
                    {
                        on10minuteMethod();
                    }
                }
                else if (i == 900 && for15inutes)
                {
                    SendAnalytics(SessionThreshold.Session_15_Minutes.ToString());
                    currentMinutes = 15;
                    if (on15minuteMethod != null)
                    {
                        on15minuteMethod();
                    }
                }
                else if (i == 1200 && for20inutes)
                {
                    SendAnalytics(SessionThreshold.Session_20_Minutes.ToString());
                    currentMinutes = 20;
                    if (on20minuteMethod != null)
                    {
                        on20minuteMethod();
                    }
                }
                else
                {


                }
            }
        }

    }


    #region Events

    private void SendAnalytics(string eventName)
    {
        if (FinzAnalysisManager.instance == null)
        {
            return;

        }
        if (!FinzAnalysisManager.instance.sendAnalytics) {
            return;
        }

#if USE_APPSFLYER || USE_APPSFLYER_6_15
        Dictionary<string, string> eventValues = new Dictionary<string, string>();
        eventValues.Add("SESSION", eventName);
        AppsFlyer.sendEvent("SESSION", eventValues);
#endif
#if USE_FIREBASE
        if (FinzAnalysisManager.Instance && FinzAnalysisManager.Instance.sendAnalytics == false)
            return;
        try
        {
            //            Debug.LogError(eventName);
            FirebaseAnalytics.LogEvent(eventName);
        }
        catch (Exception e)
        {
            Debug.Log(e);
        }

#endif
    }
    #endregion



}
