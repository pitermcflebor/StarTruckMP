using System;
using StarTruckMP.Client.UI;
using UnityEngine;

namespace StarTruckMP.Client.Components;

public class LiveDebugComponent : MonoBehaviour
{
    public LiveDebugComponent(IntPtr ptr) : base(ptr) { }

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        LiveDebug.SyncFromConfig();
        if (App.DebuggersEnabled && Input.GetKeyDown(KeyCode.F6))
            LiveDebug.Toggle();
    }

    private void OnGUI()
    {
        LiveDebug.Draw();
    }
}
