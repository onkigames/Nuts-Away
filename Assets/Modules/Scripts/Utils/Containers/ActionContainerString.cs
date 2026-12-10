using System;
using UnityEngine;

[CreateAssetMenu(fileName = "ActionContainerString", menuName = "Containers/ActionContainer/ActionContainerString")]
public class ActionContainerString : ScriptableObject
{
    public Action<string> action;

    public void FireAction(string argument)
    {
        action?.Invoke(argument);
    }
}