using ChroMapper_CameraMovement.Input;
using ChroMapper_CameraMovement.Util;
using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;
using ChroMapper_CameraMovement.Configuration;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using ChroMapper_CameraMovement.HarmonyPatches;
using ChroMapper_CameraMovement.Component;

namespace ChroMapper_CameraMovement.UserInterface
{
    public class UI : IDisposable
    {
        private sealed class TextInputState
        {
            public UITextInput NextInput;
            public int? RoundDigits;
        }

        public static readonly ExtensionButton _extensionBtn = new ExtensionButton();
        public static MainMenuUI _mainMenuUI = new MainMenuUI();
        internal static InputSettingsMenu _inputSettingsMenu;
        internal static bool TextInputLocked => textInputLockActive;
        public static SettingMenuUI _settingMenuUI = new SettingMenuUI();
        public static BookmarkMenuUI _bookmarkMenuUI = new BookmarkMenuUI();
        public static CameraControlMenuUI _cameraControlMenuUI = new CameraControlMenuUI();
        public static MultiDisplayUI _multiDisplayUI = new MultiDisplayUI();
        public static MovementPlayerUI _movementPlayerUI = new MovementPlayerUI();
        public static PackageExportMenuUI _packageExportMenuUI = new PackageExportMenuUI();
        public static bool keyDisable { get; private set; }
        public static Vector2 savedMousePos;
        public static EventSystem eventsystem;
        private static UITextInput currentInputTextInput;
        private static Dictionary<UITextInput, TextInputState> focusMoveList;
        public static bool inputFocusMoveActive;
        public static bool inputRoundActive;
        public static bool inputEndEdit;
        public static bool inputSelect;
        private static readonly Type menuActionOwner = typeof(UI);
        private static readonly Type textInputActionOwner = typeof(UITextInput);
        private static readonly Dictionary<Type, HashSet<Type>> queuedToDisableByOwner = new Dictionary<Type, HashSet<Type>>();
        private static readonly Dictionary<Type, HashSet<Type>> queuedToEnableByOwner = new Dictionary<Type, HashSet<Type>>();
        private static readonly Dictionary<Type, Dictionary<Type, bool>> keyEnableStateByOwner = new Dictionary<Type, Dictionary<Type, bool>>();
        private static bool textInputLockActive;

        internal static void RemoveTooltips(GameObject root)
        {
            foreach (var tip in root.GetComponentsInChildren<Tooltip>(true))
            {
                tip.enabled = false;
                if (Application.isPlaying) UnityEngine.Object.Destroy(tip);
                else UnityEngine.Object.DestroyImmediate(tip);
            }
        }

        private static UI registeredOwner;
        private readonly SceneResourceScope iconResources = new SceneResourceScope();
        private bool disposed;

        public UI()
        {
            registeredOwner?.Dispose();
            registeredOwner = this;
            try
            {
                byte[] data;
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ChroMapper_CameraMovement.Resources.Icon.png"))
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    data = buffer.ToArray();
                }
                var texture = iconResources.Own(new Texture2D(256, 256));
                texture.LoadImage(data);
                _extensionBtn.Icon = iconResources.Own(Sprite.Create(texture,
                    new Rect(0, 0, texture.width, texture.height), Vector2.zero, 100.0f));
                _extensionBtn.Tooltip = "CameraMovement";
                _extensionBtn.Visible = true;
                ExtensionButtons.AddButton(_extensionBtn);
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                if (!ReferenceEquals(registeredOwner, this)) return;
                registeredOwner = null;
                ExtensionButtons.RemoveButton(_extensionBtn);
                _extensionBtn.Visible = false;
                _extensionBtn.Click = null;
                _extensionBtn.Icon = null;
                ShutdownMenus();
            }
            finally { iconResources.Dispose(); }
        }

        internal static void ShutdownMenus()
        {
            var roots = PluginMenuRoots.ToArray();
            try
            {
                _inputSettingsMenu?.Shutdown();
                _bookmarkMenuUI?.ForceStopSplineEdit();
                _packageExportMenuUI?.CancelHashFetch();
            }
            finally
            {
                foreach (var root in roots)
                    if (root != null)
                    {
                        root.SetActive(false);
                        UnityEngine.Object.Destroy(root);
                    }
                _inputSettingsMenu = null;
                if (_bookmarkMenuUI != null) _bookmarkMenuUI.CommandEditor = null;
                _extensionBtn.Click = null;
                ReleasePluginActionMapLocksForShutdown();
                ResetTransientStateForShutdown(true);
            }
        }

        public void AddMenu(MapEditorUI mapEditorUI)
        {
            if (disposed) throw new ObjectDisposedException(nameof(UI));
            ShutdownMenus();
            keyDisable = false;
            currentInputTextInput = null;
            focusMoveList = new Dictionary<UITextInput, TextInputState>();
            inputFocusMoveActive = false;
            inputRoundActive = false;
            inputEndEdit = false;
            inputSelect = false;
            textInputLockActive = false;
            queuedToDisableByOwner.Clear();
            queuedToEnableByOwner.Clear();
            keyEnableStateByOwner.Clear();
            eventsystem = EventSystem.current;
            var topBarCanvas = mapEditorUI.MainUIGroup[5];
            _mainMenuUI.AddMenu(topBarCanvas);
            _settingMenuUI.AddMenu(topBarCanvas);
            _bookmarkMenuUI.AddMenu(topBarCanvas);
            _cameraControlMenuUI.AddMenu(topBarCanvas);
            _multiDisplayUI.AddMenu(topBarCanvas);
            _movementPlayerUI.AddMenu(topBarCanvas);
            _packageExportMenuUI.AddMenu(topBarCanvas);
            _inputSettingsMenu = new InputSettingsMenu();
            _inputSettingsMenu.Create(topBarCanvas);
            CoreInputCallbackPatch.WrapExisting();
        }

        private static Dictionary<Type, bool> GetOwnerActionState(Type owner)
        {
            Dictionary<Type, bool> ownerState;
            if (!keyEnableStateByOwner.TryGetValue(owner, out ownerState))
            {
                ownerState = new Dictionary<Type, bool>();
                keyEnableStateByOwner[owner] = ownerState;
            }
            return ownerState;
        }

        private static HashSet<Type> GetQueuedActions(Dictionary<Type, HashSet<Type>> queue, Type owner)
        {
            HashSet<Type> queued;
            if (!queue.TryGetValue(owner, out queued))
            {
                queued = new HashSet<Type>();
                queue[owner] = queued;
            }
            return queued;
        }

        private static void RemoveQueuedAction(Dictionary<Type, HashSet<Type>> queue, Type owner, Type actionMap)
        {
            HashSet<Type> queued;
            if (!queue.TryGetValue(owner, out queued))
                return;

            queued.Remove(actionMap);
            if (queued.Count == 0)
                queue.Remove(owner);
        }

        private static void ClearQueuedActions(Type owner)
        {
            queuedToDisableByOwner.Remove(owner);
            queuedToEnableByOwner.Remove(owner);
        }

        public static void DisableAction(Type[] actionMaps)
        {
            DisableAction(menuActionOwner, actionMaps);
        }

        public static void DisableAction(Type owner, IEnumerable<Type> actionMaps)
        {
            QueueActionMaps(owner, actionMaps, false);
        }

        public static void EnableAction(Type[] actionMaps)
        {
            EnableAction(menuActionOwner, actionMaps);
        }

        public static void EnableAction(Type owner, IEnumerable<Type> actionMaps)
        {
            QueueActionMaps(owner, actionMaps, true);
        }

        private static void QueueActionMaps(Type owner, IEnumerable<Type> actionMaps, bool enabled)
        {
            var ownerState = GetOwnerActionState(owner);
            foreach (Type actionMap in actionMaps)
            {
                bool previous;
                if (ownerState.TryGetValue(actionMap, out previous) && previous == enabled)
                    continue;

                ownerState[actionMap] = enabled;
                RemoveQueuedAction(enabled ? queuedToDisableByOwner : queuedToEnableByOwner, owner, actionMap);
                GetQueuedActions(enabled ? queuedToEnableByOwner : queuedToDisableByOwner, owner).Add(actionMap);
            }
        }

        private static EventSystem CurrentEventSystem => EventSystem.current != null ? EventSystem.current : eventsystem;

        private static IEnumerable<GameObject> PluginMenuRoots
        {
            get
            {
                if (_inputSettingsMenu?.Root != null) yield return _inputSettingsMenu.Root;
                if (_settingMenuUI?.QuickCommandMenu?.Root != null) yield return _settingMenuUI.QuickCommandMenu.Root;
                if (_mainMenuUI?._cameraMovementMainMenu != null)
                    yield return _mainMenuUI._cameraMovementMainMenu;
                if (_settingMenuUI?._cameraMovementSettingMenu != null)
                    yield return _settingMenuUI._cameraMovementSettingMenu;
                if (_settingMenuUI?._scriptMapperDiagnostics != null) yield return _settingMenuUI._scriptMapperDiagnostics;
                if (_settingMenuUI?._scriptMapperErrorNotice != null) yield return _settingMenuUI._scriptMapperErrorNotice;
                if (_settingMenuUI?._scriptMapperMenu != null) yield return _settingMenuUI._scriptMapperMenu;
                if (_bookmarkMenuUI?._cameraMovementBookmarkMenu != null)
                    yield return _bookmarkMenuUI._cameraMovementBookmarkMenu;
                if (_bookmarkMenuUI?.CommandEditor?.Root != null)
                    yield return _bookmarkMenuUI.CommandEditor.Root;
                if (_bookmarkMenuUI?._bookmarkMoveMenu != null)
                    yield return _bookmarkMenuUI._bookmarkMoveMenu;
                if (_cameraControlMenuUI?._cameraControlMenu != null)
                    yield return _cameraControlMenuUI._cameraControlMenu;
                if (_multiDisplayUI?._cameraMovementMultiDisplay != null)
                    yield return _multiDisplayUI._cameraMovementMultiDisplay;
                if (_movementPlayerUI?._movementPlayerMenu != null)
                    yield return _movementPlayerUI._movementPlayerMenu;
                if (_packageExportMenuUI?._cameraMovementPackageExportMenu != null)
                    yield return _packageExportMenuUI._cameraMovementPackageExportMenu;
            }
        }

        public static bool IsPluginUIObject(GameObject obj)
        {
            if (obj == null)
                return false;

            foreach (var menuRoot in PluginMenuRoots)
            {
                if (obj == menuRoot || obj.transform.IsChildOf(menuRoot.transform))
                    return true;
            }

            return false;
        }

        public static bool ShouldBlockPluginShortcut()
        {
            if (CoreInputPolicy.Capturing || _inputSettingsMenu?.IsOpen == true || _settingMenuUI?.QuickCommandMenu?.IsOpen == true) return true;
            if (PersistentUI.Instance != null && (PersistentUI.Instance.DialogBoxIsEnabled || PersistentUI.Instance.InputBoxIsEnabled)) return true;
            if (!Options.Instance.cameraMovementEnable)
                return true;

            if (textInputLockActive)
                return true;

            var currentEventSystem = CurrentEventSystem;
            var selectedObject = currentEventSystem != null ? currentEventSystem.currentSelectedGameObject : null;
            if (selectedObject == null)
                return false;

            return !IsPluginUIObject(selectedObject);
        }

        private static bool IsTrackedPluginTextInputObject(GameObject obj)
        {
            if (obj == null || !obj.activeInHierarchy || !IsPluginUIObject(obj))
                return false;

            foreach (var textInput in focusMoveList.Keys)
            {
                if (textInput == null)
                    continue;

                var textInputObject = textInput.gameObject;
                if (textInputObject != null && (obj == textInputObject || obj.transform.IsChildOf(textInputObject.transform)))
                    return true;

                var inputFieldObject = textInput.InputField != null ? textInput.InputField.gameObject : null;
                if (inputFieldObject != null && (obj == inputFieldObject || obj.transform.IsChildOf(inputFieldObject.transform)))
                    return true;
            }

            return false;
        }

        public static void ValidateTextInputInterceptionState()
        {
            if (!textInputLockActive || inputFocusMoveActive)
                return;

            var currentEventSystem = CurrentEventSystem;
            var selectedObject = currentEventSystem != null ? currentEventSystem.currentSelectedGameObject : null;
            if (selectedObject == null || !IsTrackedPluginTextInputObject(selectedObject))
                EndTextInputLock();
        }

        public static void ReleasePluginActionMapLocksForShutdown()
        {
            var allActionMaps = typeof(CMInput).GetNestedTypes().Where(x => x.IsInterface).ToArray();
            var owners = new[] { menuActionOwner, textInputActionOwner, typeof(DefaultCameraController),
                typeof(PlusCameraController), typeof(OrbitCameraController) };
            foreach (var owner in owners)
            {
                ClearQueuedActions(owner);
                keyEnableStateByOwner.Remove(owner);
                CMInputCallbackInstaller.ClearDisabledActionMaps(owner, allActionMaps);
            }
            // Shutdown must not defer the release when a text field changes in this frame.
            ApplyQueuedActionMaps();
            inputEndEdit = false;
            inputSelect = false;
            FlushInputInstallerQueuesImmediately();
        }

        public static void ResetTransientStateForShutdown(bool clearRegisteredInputs)
        {
            var currentEventSystem = CurrentEventSystem;
            var selectedObject = currentEventSystem != null ? currentEventSystem.currentSelectedGameObject : null;
            if (IsPluginUIObject(selectedObject))
                currentEventSystem.SetSelectedGameObject(null);

            currentInputTextInput = null;
            inputFocusMoveActive = false;
            inputRoundActive = false;
            inputEndEdit = false;
            inputSelect = false;
            textInputLockActive = false;
            keyDisable = false;
            queuedToDisableByOwner.Clear();
            queuedToEnableByOwner.Clear();
            keyEnableStateByOwner.Clear();

            if (clearRegisteredInputs)
                focusMoveList = new Dictionary<UITextInput, TextInputState>();
        }

        private static void FlushInputInstallerQueuesImmediately()
        {
            var installerType = typeof(CMInputCallbackInstaller);
            var instanceField = installerType.GetField("instance", BindingFlags.NonPublic | BindingFlags.Static);
            var updateMethod = installerType.GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
            var installer = instanceField != null ? instanceField.GetValue(null) : null;
            if (installer != null && updateMethod != null)
                updateMethod.Invoke(installer, null);
        }

        private static void BeginTextInputLock(UITextInput textInput)
        {
            if (inputFocusMoveActive)
                return;

            if (!textInputLockActive)
            {
                textInputLockActive = true;
                Plugin.movement?.KeyDisable();
            }

            currentInputTextInput = textInput;
            inputSelect = true;
        }

        private static void EndTextInputLock()
        {
            if (inputFocusMoveActive)
                return;

            bool wasLocked = textInputLockActive;
            currentInputTextInput = null;
            inputEndEdit = true;
            textInputLockActive = false;
            if (wasLocked) CameraInputBindings.RefreshEnabled();
        }

        public static void ClearCurrentInputSelection(GameObject scope = null)
        {
            var currentEventSystem = CurrentEventSystem;
            var selectedObject = currentEventSystem != null ? currentEventSystem.currentSelectedGameObject : null;

            if (scope != null && selectedObject != null && !selectedObject.transform.IsChildOf(scope.transform))
                return;

            currentEventSystem?.SetSelectedGameObject(null);
            EndTextInputLock();
        }

        internal static void ShowMenu(GameObject menu)
        {
            if (menu == null) return;
            menu.SetActive(true);
            menu.transform.SetAsLastSibling();
        }

        public static void HideMenu(GameObject menu, bool updateKeyDisableCheck = true)
        {
            if (menu == null)
                return;

            if (menu == _bookmarkMenuUI?._bookmarkMoveMenu)
                _bookmarkMenuUI.CancelMove();
            if (menu == _bookmarkMenuUI?._cameraMovementBookmarkMenu)
                _bookmarkMenuUI?.ForceStopSplineEdit();

            ClearCurrentInputSelection(menu);
            menu.SetActive(false);

            if (updateKeyDisableCheck)
                KeyDisableCheck();
        }

        private static bool IsMenuOpen(GameObject root) => root != null && root.activeSelf;

        public static void KeyDisableCheck()
        {
            if (Options.Instance.cameraMovementEnable && Options.Instance.mappingDisable && ((_inputSettingsMenu?.IsOpen == true) || (_settingMenuUI?.QuickCommandMenu?.IsOpen == true) || (_settingMenuUI._scriptMapperDiagnostics != null && _settingMenuUI._scriptMapperDiagnostics.activeSelf) || (_settingMenuUI._scriptMapperMenu != null && _settingMenuUI._scriptMapperMenu.activeSelf) || IsMenuOpen(_settingMenuUI?._cameraMovementSettingMenu) || IsMenuOpen(_bookmarkMenuUI?._cameraMovementBookmarkMenu) ||
                IsMenuOpen(_cameraControlMenuUI?._cameraControlMenu) || IsMenuOpen(_multiDisplayUI?._cameraMovementMultiDisplay) || IsMenuOpen(_movementPlayerUI?._movementPlayerMenu) || Options.Instance.subCamera ||
                (_packageExportMenuUI._cameraMovementPackageExportMenu != null && _packageExportMenuUI._cameraMovementPackageExportMenu.activeSelf) || Options.Instance.movement || Options.Instance.uIhidden || Options.Instance.bookmarkLines))
            {
                // CoreInputPolicy filters each action independently.
                keyDisable = true;
            }
            else
            {
                keyDisable = false;
            }
        }

        public static void QueuedActionMaps()
        {
            ValidateTextInputInterceptionState();

            // ChroMapper 0.8.629辺りからTextInputをマウスで行き来するとキー操作無効になるので対策
            // 同じフレームで同じActionMapに対してEnable、Disableするとなるっぽい
            if (inputEndEdit && inputSelect)
            {
                ClearQueuedActions(textInputActionOwner);
                inputEndEdit = false;
                inputSelect = false;
                return;
            }
            ApplyQueuedActionMaps();
            inputEndEdit = false;
            inputSelect = false;
        }

        private static void ApplyQueuedActionMaps()
        {
            foreach (var ownerQueue in queuedToDisableByOwner.ToArray())
            {
                if (ownerQueue.Value.Count == 0)
                    continue;

                CMInputCallbackInstaller.DisableActionMaps(ownerQueue.Key, ownerQueue.Value.ToArray());
            }
            queuedToDisableByOwner.Clear();
            foreach (var ownerQueue in queuedToEnableByOwner.ToArray())
            {
                if (ownerQueue.Value.Count == 0)
                    continue;

                CMInputCallbackInstaller.ClearDisabledActionMaps(ownerQueue.Key, ownerQueue.Value.ToArray());
            }
            queuedToEnableByOwner.Clear();
        }

        public static void SetLockState(bool lockMouse)
        {
            if (!lockMouse) CameraController_SetLockStatePatch.OriginalSetLockStateDisable = false;
            var mouseLocked = Cursor.lockState == CursorLockMode.Locked;
            if (lockMouse && !mouseLocked)
            {
                savedMousePos = Mouse.current.position.ReadValue();
                Cursor.lockState = CursorLockMode.Locked;
                CameraController_SetLockStatePatch.OriginalSetLockStateDisable = true;
            }
            else if (!lockMouse && mouseLocked)
            {
                Cursor.lockState = CursorLockMode.None;
                Mouse.current?.WarpCursorPosition(savedMousePos);
            }
        }

        public static void InputFocusMove(InputAction.CallbackContext context)
        {
            if (!CameraInputBindings.ShouldDispatch(context)) return;
            if (!context.ReadValueAsButton())
            {
                inputFocusMoveActive = false;
                return;
            }
            if (inputFocusMoveActive)
                return;
            inputFocusMoveActive = true;
            TextInputState currentInput;
            if (currentInputTextInput != null && focusMoveList.TryGetValue(currentInputTextInput, out currentInput))
            {
                if (currentInput.NextInput == null)
                    return;

                if (focusMoveList.ContainsKey(currentInput.NextInput))
                {
                    currentInput.NextInput.InputField.Select();
                    currentInputTextInput = currentInput.NextInput;
                }
            }
        }
        public static void InputRound(InputAction.CallbackContext context, int up)
        {
            if (!CameraInputBindings.ShouldDispatch(context)) return;
            if (context.canceled)
            {
                inputRoundActive = false;
                return;
            }

            if (!context.performed || inputRoundActive)
                return;

            inputRoundActive = true;
            TextInputState currentInput;
            if (currentInputTextInput != null && focusMoveList.TryGetValue(currentInputTextInput, out currentInput))
            {
                if (currentInput.RoundDigits == null)
                    return;
                var roundDigits = (int)currentInput.RoundDigits;
                double value;
                if (double.TryParse(currentInputTextInput.InputField.text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture.NumberFormat, out value))
                {
                    value = StepInputValue(value, roundDigits, up);
                    currentInputTextInput.InputField.text = value.ToString();
                }
            }
        }

        private static double StepInputValue(double value, int roundDigits, int up)
        {
            value += Math.Pow(10, -roundDigits) * up;
            var digits = roundDigits - (int)Math.Log10(Math.Abs(up));
            value *= Math.Pow(10, digits);
            value = Math.Round(value, MidpointRounding.AwayFromZero);
            value *= Math.Pow(10, -digits);
            return value;
        }

        public static UIButton AddButton(Transform parent, string title, string text, UnityAction onClick)
        {
            return AddButton(parent, title, text, 12, onClick);
        }
        public static UIButton AddButton(Transform parent, string title, string text, float fontSize, UnityAction onClick)
        {
            var button = UnityEngine.Object.Instantiate(PersistentUI.Instance.ButtonPrefab, parent);
            button.name = title;
            button.Button.onClick.AddListener(onClick);
            button.SetText(text);
            button.Text.enableAutoSizing = false;
            button.Text.fontSize = fontSize;
            return button;
        }

        public static (RectTransform, TextMeshProUGUI) AddLabel(Transform parent, string title, string text, Vector2 pos, float width = 110, float height = 24)
        {
            var label = AddLabel(parent, title, text);
            MoveTransform(label.Item1, width, height, 0.5f, 1, pos.x, pos.y);
            return label;
        }
        public static (RectTransform, TextMeshProUGUI) AddLabel(Transform parent, string title, string text, TextAlignmentOptions alignment = TextAlignmentOptions.Center, float fontSize = 16)
        {
            var entryLabel = new GameObject(title + " Label", typeof(TextMeshProUGUI));
            var rectTransform = (RectTransform)entryLabel.transform;
            rectTransform.SetParent(parent);
            var textComponent = entryLabel.GetComponent<TextMeshProUGUI>();
            textComponent.name = title;
            textComponent.font = PersistentUI.Instance.ButtonPrefab.Text.font;
            textComponent.alignment = alignment;
            textComponent.fontSize = fontSize;
            textComponent.text = text;
            return (rectTransform, textComponent);
        }

        public static (RectTransform, TextMeshProUGUI, UITextInput) AddTextInput(Transform parent, string title, string text, string value, UnityAction<string> onChange, int? roundDigits = null)
        {
            var label = AddLabel(parent, title, text, TextAlignmentOptions.Right, 12);
            return (label.Item1, label.Item2, AddTextInput(parent, title, value, TextAlignmentOptions.Left, 10, onChange, roundDigits));
        }
        public static UITextInput AddTextInput(Transform parent, string title, string value, TextAlignmentOptions alignment, float fontSize, UnityAction<string> onChange, int? roundDigits = null)
        {
            var textInput = UnityEngine.Object.Instantiate(PersistentUI.Instance.TextInputPrefab, parent);
            textInput.GetComponent<Image>().pixelsPerUnitMultiplier = 3;
            textInput.name = title;
            textInput.InputField.text = value;
            textInput.InputField.onFocusSelectAll = false;
            textInput.InputField.textComponent.alignment = alignment;
            textInput.InputField.textComponent.fontSize = fontSize;
            textInput.InputField.onValueChanged.AddListener(onChange);
            RegisterTextInputInteraction(textInput, roundDigits);
            return textInput;
        }

        private static void RegisterTextInputInteraction(UITextInput textInput, int? roundDigits)
        {
            textInput.InputField.onEndEdit.AddListener(delegate {
                EndTextInputLock();
            });
            textInput.InputField.onDeselect.AddListener(_ => {
                EndTextInputLock();
            });
            textInput.InputField.onSelect.AddListener(delegate {
                BeginTextInputLock(textInput);
            });
            focusMoveList.Add(textInput, new TextInputState { RoundDigits = roundDigits });
        }

        public static void SetTextInputFocusMove(UITextInput textInput, UITextInput nextInput)
        {
            if (textInput == null)
                return;

            TextInputState state;
            if (!focusMoveList.TryGetValue(textInput, out state))
            {
                state = new TextInputState();
                focusMoveList[textInput] = state;
            }

            state.NextInput = nextInput;
        }

        public static (RectTransform, TextMeshProUGUI, Toggle) AddCheckbox(Transform parent, string title, string text, Vector2 pos, bool value, UnityAction<bool> onClick)
        {
            var checkBox = AddCheckbox(parent, title, text, value, onClick);
            MoveTransform(checkBox.Item1, 80, 16, 0.5f, 1, pos.x + 10, pos.y + 5);
            MoveTransform(checkBox.Item3.transform, 100, 25, 0.5f, 1, pos.x, pos.y);
            return checkBox;
        }
        public static (RectTransform, TextMeshProUGUI, Toggle) AddCheckbox(Transform parent, string title, string text, bool value, UnityAction<bool> onClick)
        {
            var label = AddLabel(parent, title, text, TextAlignmentOptions.Left, 12);
            return (label.Item1, label.Item2, AddCheckbox(parent, value, onClick));
        }
        public static Toggle AddCheckbox(Transform parent, bool value, UnityAction<bool> onClick)
        {
            var original = GameObject.Find("Strobe Generator").GetComponentInChildren<Toggle>(true);
            var toggleObject = UnityEngine.Object.Instantiate(original, parent.transform);
            var toggleComponent = toggleObject.GetComponent<Toggle>();
            var colorBlock = toggleComponent.colors;
            colorBlock.normalColor = Color.white;
            toggleComponent.colors = colorBlock;
            toggleComponent.isOn = value;
            toggleComponent.onValueChanged.AddListener(onClick);
            return toggleComponent;
        }

        public static UIDropdown AddDropdown(Transform parent, List<string> options, int value, UnityAction<int> onChange)
        {
            var dropdown = UnityEngine.Object.Instantiate(PersistentUI.Instance.DropdownPrefab, parent);
            dropdown.SetOptions(options);
            dropdown.Dropdown.onValueChanged.AddListener(onChange);
            dropdown.Dropdown.SetValueWithoutNotify(value);
            var image = dropdown.GetComponent<Image>();
            image.color = new Color(0.35f, 0.35f, 0.35f, 1f);
            image.pixelsPerUnitMultiplier = 1.5f;
            return dropdown;
        }

        internal static void ConfigureQuickCommandDropdown(UIDropdown control, float fontSize)
        {
            var dropdown = control.Dropdown;
            var caption = dropdown.captionText;
            // Host prefab padding removes 13 pixels vertically, hiding text at height 20.
            caption.rectTransform.anchorMin = Vector2.zero;
            caption.rectTransform.anchorMax = Vector2.one;
            caption.rectTransform.offsetMin = new Vector2(4, 0);
            caption.rectTransform.offsetMax = new Vector2(-16, 0);
            caption.margin = Vector4.zero;
            caption.fontSize = fontSize;
            caption.enableAutoSizing = false;
            caption.alignment = TextAlignmentOptions.Left;
            caption.richText = false;
            caption.enableWordWrapping = false;
            caption.overflowMode = TextOverflowModes.Ellipsis;
            var arrow = dropdown.transform.Find("Arrow") as RectTransform;
            if (arrow != null)
            {
                arrow.anchorMin = arrow.anchorMax = new Vector2(1, .5f);
                arrow.pivot = new Vector2(.5f, .5f);
                arrow.sizeDelta = new Vector2(10, 10);
                arrow.anchoredPosition = new Vector2(-8, 0);
            }
            if (dropdown.itemText != null)
            {
                dropdown.itemText.richText = false;
                dropdown.itemText.enableWordWrapping = false;
                dropdown.itemText.overflowMode = TextOverflowModes.Ellipsis;
            }
            if (dropdown.template != null)
            {
                float height = dropdown.template.rect.height;
                dropdown.template.anchorMin = dropdown.template.anchorMax = new Vector2(1, 0);
                dropdown.template.pivot = new Vector2(1, 1);
                dropdown.template.anchoredPosition = new Vector2(0, 2);
                dropdown.template.sizeDelta = new Vector2(Mathf.Max(180, ((RectTransform)control.transform).rect.width), height);
            }
        }

        public static GameObject SetMenu(GameObject obj, CanvasGroup canvas, Action posSave, float sizeX, float sizeY, float anchorPosX, float anchorPosY, float anchorX = 1, float anchorY = 1, float pivotX = 1, float pivotY = 1)
        {
            SetMenu(obj, canvas, posSave);
            AttachTransform(obj, sizeX, sizeY, anchorX, anchorY, anchorPosX, anchorPosY, pivotX, pivotY);
            AttachImage(obj, new Color(0.24f, 0.24f, 0.24f));
            return obj;
        }

        public static GameObject SetMenu(GameObject obj, CanvasGroup canvas, Action posSave)
        {
            obj.transform.parent = canvas.transform;
            var dragWindow = obj.AddComponent<DragWindowController>();
            dragWindow.canvas = canvas.GetComponent<Canvas>();
            dragWindow.OnDragWindow += posSave;
            return obj;
        }
        public static void AttachImage(GameObject obj, Color color)
        {
            var imageSetting = obj.AddComponent<Image>();
            imageSetting.sprite = PersistentUI.Instance.Sprites.Background;
            imageSetting.type = Image.Type.Sliced;
            imageSetting.color = color;
        }

        public static RectTransform AttachTransform(GameObject obj, float sizeX, float sizeY, float anchorX, float anchorY, float anchorPosX, float anchorPosY, float pivotX = 0.5f, float pivotY = 0.5f)
        {
            var rectTransform = obj.AddComponent<RectTransform>();
            MoveTransform(rectTransform, sizeX, sizeY, anchorX, anchorY, anchorPosX, anchorPosY, pivotX, pivotY);
            return rectTransform;
        }

        public static void MoveTransform(Transform transform, float sizeX, float sizeY, float anchorX, float anchorY, float anchorPosX, float anchorPosY, float pivotX = 0.5f, float pivotY = 0.5f)
        {
            if (!(transform is RectTransform rectTransform)) return;
            MoveTransform(rectTransform, sizeX, sizeY, anchorX, anchorY, anchorPosX, anchorPosY, pivotX, pivotY);
        }

        public static void MoveTransform(RectTransform rectTransform, float sizeX, float sizeY, float anchorX, float anchorY, float anchorPosX, float anchorPosY, float pivotX = 0.5f, float pivotY = 0.5f)
        {
            rectTransform.localScale = new Vector3(1, 1, 1);
            rectTransform.sizeDelta = new Vector2(sizeX, sizeY);
            rectTransform.pivot = new Vector2(pivotX, pivotY);
            rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(anchorX, anchorY);
            rectTransform.anchoredPosition = new Vector3(anchorPosX, anchorPosY, 0);
        }
    }
}
