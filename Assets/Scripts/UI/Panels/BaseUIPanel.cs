using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

public class BaseUIPanel : MonoBehaviour
{
    [SerializeField] private CanvasGroup mainCanvasGroup;
    [SerializeField] private ActionContainer onOpen;
    [SerializeField] private ActionContainer onClose;
    [SerializeField] private UnityEvent onOpenEvent;
    [SerializeField] private UnityEvent onCloseEvent;

    protected CanvasGroup MainCanvasGroup => mainCanvasGroup;

    public virtual void Start()
    {
        Init();
    }

    public virtual void OnDestroy()
    {
        RemoveListener();
    }

    private void OnDisable()
    {
        RemoveListener();
    }

    public void Init()
    {
        if(onOpen != null) onOpen.action+= Open;
        if(onClose != null) onClose.action+= Close;
        if(onOpenEvent != null) onOpenEvent.AddListener(Open);
        if(onCloseEvent != null) onCloseEvent.AddListener(Close);
    } public void RemoveListener()
    {
        if(onOpen != null) onOpen.action-= Open;
        if(onClose != null) onClose.action-= Close;
        if(onOpenEvent != null) onOpenEvent.RemoveListener(Open);
        if(onCloseEvent != null) onCloseEvent.RemoveListener(Close);
    }
    [NaughtyAttributes.Button]
    public virtual  void Open()
    {
        mainCanvasGroup.alpha = 1;
        mainCanvasGroup.blocksRaycasts = true;
        mainCanvasGroup.interactable = true;
    }
    [NaughtyAttributes.Button]
    public virtual void Close()
    {
        mainCanvasGroup.alpha = 0;
        mainCanvasGroup.blocksRaycasts = false;
        mainCanvasGroup.interactable = false;
    }
}
