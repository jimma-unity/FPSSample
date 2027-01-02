using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

public class ActiveSubmenuTracker : MonoBehaviour
{
    void Start()
    {
        m_Animator = GetComponent<Animator>();
        m_StateDrivenCamera = GetComponent<CinemachineStateDrivenCamera>();
    }

    void Update()
    {
        if (Game.game && Game.game.clientFrontend)
        {
            m_Animator.SetInteger("Menu_Number", Game.game.clientFrontend.ActiveMainMenuNumber);
        }
        else
            m_Animator.SetInteger("Menu_Number", -1);

        ActivateCameraForState();
    }

    // The submenu cameras are switched off in the scene, and their timelines start when they are switched on.
    // Since version 3, Cinemachine only picks cameras that are already on, so we have to switch them on here
    void ActivateCameraForState()
    {
        var layer = m_StateDrivenCamera.LayerIndex;
        var state = m_Animator.IsInTransition(layer) ? m_Animator.GetNextAnimatorStateInfo(layer) : m_Animator.GetCurrentAnimatorStateInfo(layer);
        foreach (var instruction in m_StateDrivenCamera.Instructions)
        {
            if (instruction.FullHash == state.fullPathHash && instruction.Camera != null && !instruction.Camera.gameObject.activeSelf)
                instruction.Camera.gameObject.SetActive(true);
        }
    }

    Animator m_Animator;
    CinemachineStateDrivenCamera m_StateDrivenCamera;
}
