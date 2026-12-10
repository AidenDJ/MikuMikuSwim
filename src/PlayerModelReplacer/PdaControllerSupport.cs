using System;using System.Collections.Generic;using UnityEngine;using UnityEngine.UI;using UnityEngine.EventSystems;
namespace MikuPlayerReplacer
{
 internal sealed partial class PdaModelTab
 {
  private Selectable _controllerLastFocus;private EventSystem _controllerSystem;private bool _controllerNavigationWasEnabled;private float _controllerRepeat;private Vector2 _controllerDirection;private RectTransform _controllerBorder;
  private readonly List<Selectable> _controllerChoices=new List<Selectable>();
  private void ReleaseController()
  {
   if(_controllerSystem!=null)_controllerSystem.sendNavigationEvents=_controllerNavigationWasEnabled;
   _controllerSystem=null;_controllerDirection=Vector2.zero;if(_controllerBorder!=null)_controllerBorder.gameObject.SetActive(false);
  }
  private bool OwnsControllerFocus(GameObject node){return node!=null&&_root!=null&&node.transform.IsChildOf(_root);}
  private void UpdateController()
  {
   if(!IsShowing||_root==null||GameInput.PrimaryDevice!=GameInput.Device.Controller){ReleaseController();return;}
   var system=EventSystem.current;if(system==null)return;
   bool activated=_controllerSystem!=system;
   if(activated){ReleaseController();_controllerSystem=system;_controllerNavigationWasEnabled=system.sendNavigationEvents;system.sendNavigationEvents=false;}
   var selected=OwnsControllerFocus(system.currentSelectedGameObject)?system.currentSelectedGameObject.GetComponent<Selectable>():null;
   if(selected==null&&_controllerLastFocus!=null&&OwnsControllerFocus(_controllerLastFocus.gameObject)&&_controllerLastFocus.IsActive()&&_controllerLastFocus.IsInteractable()){selected=_controllerLastFocus;FocusController(selected);}
   if(selected==null||!selected.IsActive()||!selected.IsInteractable()){RefreshControllerChoices();if(_controllerChoices.Count==0)return;selected=_controllerChoices[0];FocusController(selected);}
   if(activated){FocusController(selected);return;}
   Vector2 direction=new Vector2(GameInput.GetButtonHeld(GameInput.Button.UIRight)?1:GameInput.GetButtonHeld(GameInput.Button.UILeft)?-1:0,GameInput.GetButtonHeld(GameInput.Button.UIUp)?1:GameInput.GetButtonHeld(GameInput.Button.UIDown)?-1:0);
   if(direction!=Vector2.zero&&(direction!=_controllerDirection||Time.unscaledTime>=_controllerRepeat))
   {
    _controllerRepeat=Time.unscaledTime+(direction!=_controllerDirection?.35f:.09f);var slider=selected as Slider;
    if(slider!=null&&direction.x!=0&&direction.y==0)AdjustControllerSlider(slider,direction.x);
    else MoveControllerFocus(selected,direction);
   }
   _controllerDirection=direction;
   if(GameInput.GetButtonDown(GameInput.Button.UIAdjustLeft)||GameInput.GetButtonDown(GameInput.Button.UIAdjustRight))
   {var slider=selected as Slider;if(slider!=null)AdjustControllerSlider(slider,GameInput.GetButtonDown(GameInput.Button.UIAdjustLeft)?-1:1);}
   if(GameInput.GetButtonDown(GameInput.Button.UISubmit))ExecuteEvents.Execute(system.currentSelectedGameObject,new BaseEventData(system),ExecuteEvents.submitHandler);
   if(GameInput.GetButtonDown(GameInput.Button.UICancel))ReleaseController();
  }
  private static void AdjustControllerSlider(Slider slider,float direction)
  {float step=slider.wholeNumbers?1f:Mathf.Max(.0001f,(slider.maxValue-slider.minValue)/100f);slider.value=Mathf.Clamp(slider.value+direction*step,slider.minValue,slider.maxValue);}
  private void RefreshControllerChoices()
  {_controllerChoices.Clear();foreach(var node in _root.GetComponentsInChildren<Selectable>(false))if(node.IsActive()&&node.IsInteractable())_controllerChoices.Add(node);}
  private Vector2 ControllerCenter(Selectable node)
  {var rect=node.transform as RectTransform;return _root.InverseTransformPoint(rect!=null?rect.TransformPoint(rect.rect.center):node.transform.position);}
  private void MoveControllerFocus(Selectable current,Vector2 direction)
  {
   RefreshControllerChoices();Vector2 origin=ControllerCenter(current);direction.Normalize();float best=float.PositiveInfinity;Selectable next=null;
   foreach(var node in _controllerChoices){if(node==current)continue;Vector2 delta=ControllerCenter(node)-origin;float along=Vector2.Dot(delta,direction);if(along<=.01f)continue;float score=delta.sqrMagnitude/along;if(score<best){best=score;next=node;}}
   if(next!=null)FocusController(next);
  }
  private void FocusController(Selectable selected)
  {
   var system=_controllerSystem!=null?_controllerSystem:EventSystem.current;if(system==null)return;system.SetSelectedGameObject(selected.gameObject);_controllerLastFocus=selected;
   if(_controllerBorder==null){var node=MmsObjects.NewRectObject("MmsControllerFocus");_controllerBorder=MmsObjects.AsRect(node.transform);var layout=node.AddComponent<LayoutElement>();layout.ignoreLayout=true;var image=node.AddComponent<Image>();image.raycastTarget=false;image.color=new Color(.15f,.8f,1f,.18f);}
   _controllerBorder.SetParent(selected.transform,false);_controllerBorder.anchorMin=Vector2.zero;_controllerBorder.anchorMax=Vector2.one;_controllerBorder.offsetMin=Vector2.zero;_controllerBorder.offsetMax=Vector2.zero;_controllerBorder.gameObject.SetActive(true);
   var scroll=selected.GetComponentInParent<ScrollRect>();if(scroll==null||scroll.viewport==null||scroll.content==null)return;
   #if !ANDROID_PORT
   Canvas.ForceUpdateCanvases();Bounds bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport,selected.transform);var viewport=scroll.viewport.rect;Vector2 position=scroll.content.anchoredPosition;
   if(bounds.min.y<viewport.yMin)position.y+=viewport.yMin-bounds.min.y;else if(bounds.max.y>viewport.yMax)position.y+=viewport.yMax-bounds.max.y;
   scroll.content.anchoredPosition=position;
#endif
  }
 }
}
