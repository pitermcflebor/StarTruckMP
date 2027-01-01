using System;
using StarTruckMP.Client.UI;
using UnityEngine;

namespace StarTruckMP.Client.Components;

public class CoOpMenuComponent : MonoBehaviour
{
    public CoOpMenuComponent(IntPtr ptr) : base(ptr) { }

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        CoOpMenu.Tick();
        if (CoOpMenu.Visible && Input.GetKeyDown(KeyCode.Escape))
        {
            if (CoOpUi.Focus != null)
                CoOpUi.CancelEdit();
            else
                CoOpMenu.Close();
        }
    }

    private void OnGUI()
    {
        try
        {
            CoOpMenu.Draw();
        }
        catch (Exception ex)
        {
            App.Log?.LogError("Co-Op panel OnGUI failed: " + ex);
        }
    }
}
