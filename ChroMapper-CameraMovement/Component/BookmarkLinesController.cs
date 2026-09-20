using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using ChroMapper_CameraMovement.Configuration;

namespace ChroMapper_CameraMovement.Component
{
    public class BookmarkLinesController : MonoBehaviour
    {
        public TextMeshProUGUI bookmarkLinePrefab;
        public AudioTimeSyncController atsc;
        public RectTransform parent;
        public Transform frontNoteGridScaling;
        public List<BookmarkContainer> bookmarkContainers = new List<BookmarkContainer>();
        public readonly Dictionary<BookmarkContainer, (TextMeshProUGUI, bool)> bookmarkTexts = new Dictionary<BookmarkContainer, (TextMeshProUGUI, bool)>();
        public const float bookmarkXposition = -6f;

        private BookmarkContainer editTarget;
        private BookmarkContainer movingTarget;
        private float previewSongBeat;

        public void SetMovePreview(BookmarkContainer target, float songBeat)
        {
            if (ReferenceEquals(target, movingTarget) && previewSongBeat == songBeat) return;
            var previous = movingTarget;
            movingTarget = target;
            previewSongBeat = songBeat;
            if (previous != null && previous != target && bookmarkTexts.ContainsKey(previous))
            {
                bookmarkTexts[previous].Item1.alpha = 1;
                bookmarkTexts[previous].Item1.transform.localPosition = new Vector3(bookmarkXposition,
                    previous.Data.SongBpmTime * EditorScaleController.EditorScale, 0);
            }
            if (target != null && bookmarkTexts.ContainsKey(target))
                bookmarkTexts[target].Item1.transform.localPosition = new Vector3(bookmarkXposition,
                    previewSongBeat * EditorScaleController.EditorScale, 0);
            if (init) RefreshVisibility();
        }

        private float DisplayBeat(BookmarkContainer bookmark) => bookmark == movingTarget ? previewSongBeat : bookmark.Data.SongBpmTime;

        private void UpdateMoveBlink(float elapsed)
        {
            if (movingTarget != null && bookmarkTexts.ContainsKey(movingTarget))
                bookmarkTexts[movingTarget].Item1.alpha = Mathf.Repeat(elapsed, 1f) < 0.5f ? 1f : 0.25f;
        }

        public void SetEditTarget(BookmarkContainer target)
        {
            if (ReferenceEquals(editTarget, target)) return;
            var previous = editTarget;
            editTarget = target;
            RefreshLabel(previous);
            RefreshLabel(target);
        }

        private void RefreshLabel(BookmarkContainer bookmark)
        {
            if (bookmark == null || !bookmarkTexts.ContainsKey(bookmark)) return;
            bookmarkTexts[bookmark].Item1.text = FormatLabel(bookmark, bookmarkContainers.IndexOf(bookmark) + 1);
        }

        private string FormatLabel(BookmarkContainer bookmark, int number)
        {
            var label = $"{number}: {bookmark.Data.Name}";
            if (bookmark == editTarget)
                label = $"<mark=#BCEFFF50><b>{label}</b></mark>";
            return $"<mark=#{ColorUtility.ToHtmlStringRGB(bookmark.Data.Color)}50><size=30%><voffset=0.2><s> <indent=6> </s></voffset></size></mark> <size={Options.Instance.bookmarkLinesFontSize}%>{label}</size><color=#00000000>.</color>";
        }

        public bool init;
        public float previousAtscBeat = -1;

        private void Start()
        {
            EditorScaleController.EditorScaleChangedEvent += EditorScaleUpdated;
        }

        private void LateUpdate()
        {
            if (!Options.Instance.cameraMovementEnable || !Options.Instance.bookmarkEdit ||
                ChroMapper_CameraMovement.UserInterface.UI._bookmarkMenuUI._cameraMovementBookmarkMenu?.activeInHierarchy != true)
            {
                ChroMapper_CameraMovement.UserInterface.UI._bookmarkMenuUI.CancelMove();
                SetEditTarget(null);
            }
            UpdateMoveBlink(Time.unscaledTime);
            if (!init || (atsc.CurrentSongBpmTime == previousAtscBeat && movingTarget == null)) return;
            previousAtscBeat = atsc.CurrentSongBpmTime;
            RefreshVisibility();
        }

        private void OnDestroy()
        {
            EditorScaleController.EditorScaleChangedEvent -= EditorScaleUpdated;
        }

        private void EditorScaleUpdated(float obj) => RefreshPositions();

        public void RefreshBookmarkLines(List<BookmarkContainer> bc)
        {
            bookmarkContainers = bc;
            init = false;
            var checkContainers = bookmarkTexts.Keys.ToList();
            var counter = 1;
            bookmarkContainers.ForEach(bookmark =>
            {
                checkContainers.Remove(bookmark);
                if (!bookmarkTexts.ContainsKey(bookmark))
                {
                    var text = Instantiate(bookmarkLinePrefab, parent);
                    text.transform.localPosition = new Vector3(bookmarkXposition, bookmark.Data.SongBpmTime * EditorScaleController.EditorScale, 0);
                    bookmarkTexts.Add(bookmark, (text, true));
                }
                bookmarkTexts[bookmark].Item1.text = FormatLabel(bookmark, counter);
                counter++;
            });
            checkContainers.ForEach(Container =>
            {
                Destroy(bookmarkTexts[Container].Item1.gameObject);
                bookmarkTexts.Remove(Container);
            });

            init = true;
            RefreshVisibility();
            RefreshPositions();
        }

        private void RefreshVisibility()
        {
            var currentBeat = atsc.CurrentSongBpmTime;
            var beatsAhead = frontNoteGridScaling.localScale.z / EditorScaleController.EditorScale;
            var beatsBehind = beatsAhead / 4f;

            foreach (var kvp in bookmarkContainers)
            {
                var time = DisplayBeat(kvp);
                var text = bookmarkTexts[kvp].Item1;
                var enabled = time >= currentBeat - beatsBehind && time <= currentBeat + beatsAhead;

                if (bookmarkTexts[kvp].Item2 != enabled)
                {
                    text.gameObject.SetActive(enabled);
                    bookmarkTexts[kvp] = (text, enabled);
                }
            }
        }

        private void RefreshPositions()
        {
            foreach (var kvp in bookmarkContainers)
                bookmarkTexts[kvp].Item1.transform.localPosition = new Vector3(bookmarkXposition, DisplayBeat(kvp) * EditorScaleController.EditorScale, 0);
        }
    }
}
