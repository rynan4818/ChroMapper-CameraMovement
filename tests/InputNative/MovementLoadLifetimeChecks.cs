using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ChroMapper_CameraMovement.Component;
using ChroMapper_CameraMovement.Configuration;
using ChroMapper_CameraMovement.Controller;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class MovementLoadLifetimeChecks
{
    internal static IEnumerator Run(Action<bool, string> check, GameObject avatar, GameObject saber, string path)
    {
        var metadata = MovementRecordReader.ReadMetaData(path);
        var options = Options.Instance;
        float savedX = options.originXoffset, savedScale = options.avatarCameraScale;
        string savedPattern = options.deletePattan;
        GameObject temporary = null;
        var player = new MovementPlayerController();
        Task Frames(string file, MovementJson meta, int[] indexes, Vector3 origin, List<MovementData> frames)
        {
            for (int i = 0; i < meta.recordCount; i++)
                frames.Add(new MovementData { songTime = i, position = indexes.Select(_ => origin).ToList(),
                    rotation = indexes.Select(_ => Quaternion.identity).ToList() });
            return Task.CompletedTask;
        }
        Task<MovementJson> Ready(string file) => Task.FromResult(metadata);
        try
        {
            CameraMovementController.movementPlayerOptions.movementFileName = path;
            int reads = 0, records = 0;
            string recordPath = null; Vector3 recordOrigin = default;
            var pending = new TaskCompletionSource<MovementJson>();
            Task first = player.SetMovementDataAsync(avatar, saber, file => { reads++; return pending.Task; },
                (file, meta, indices, origin, frames) => { records++; recordPath = file; recordOrigin = origin; return Frames(file, meta, indices, origin, frames); });
            check(player._initActive && !player._init && player._movementData == null, "pending request does not publish partial fields");
            Task duplicate = player.SetMovementDataAsync(avatar, saber, file => { reads++; return pending.Task; }, Frames);
            check(duplicate.IsCompleted && reads == 1, "duplicate request remains single");
            options.originXoffset = 99; options.avatarCameraScale = 8; options.deletePattan = "[";
            pending.SetResult(metadata); while (!first.IsCompleted) yield return null;
            first.GetAwaiter().GetResult();
            check(player._init && !player._initActive && records == 1 && recordPath == path, "completed request commits once");
            check(recordOrigin.x == savedX && avatar.transform.localScale == Vector3.one * savedScale &&
                player._movementData[0].position[0].x == savedX, "mapping scale pattern and binary origin use request snapshot");
            options.originXoffset = savedX; options.avatarCameraScale = savedScale; options.deletePattan = savedPattern;

            player.CancelPendingLoad(); pending = new TaskCompletionSource<MovementJson>(); records = 0;
            Task changed = player.SetMovementDataAsync(avatar, saber, _ => pending.Task,
                (file, meta, indices, origin, frames) => { records++; return Frames(file, meta, indices, origin, frames); });
            CameraMovementController.movementPlayerOptions.movementFileName = path + ".other";
            pending.SetResult(metadata); while (!changed.IsCompleted) yield return null;
            check(!changed.IsFaulted && !player._init && !player._initActive && records == 0 &&
                player._loadMovementFileName == null, "changed path rejects old metadata before binary read");
            CameraMovementController.movementPlayerOptions.movementFileName = path;

            var oldMeta = new TaskCompletionSource<MovementJson>(); var newMeta = new TaskCompletionSource<MovementJson>();
            Task old = player.SetMovementDataAsync(avatar, saber, _ => oldMeta.Task, Frames);
            player.CancelPendingLoad(); player.CancelPendingLoad();
            check(!player._initActive && !player._init, "cancel is immediate and repeatable");
            Task next = player.SetMovementDataAsync(avatar, saber, _ => newMeta.Task, Frames);
            oldMeta.SetResult(metadata); while (!old.IsCompleted) yield return null;
            check(!old.IsFaulted && player._initActive && !player._init, "old metadata completion preserves newer busy state");
            newMeta.SetResult(metadata); while (!next.IsCompleted) yield return null;
            check(!next.IsFaulted && player._init && !player._initActive, "new request succeeds after cancel");

            player.CancelPendingLoad();
            var oldFramesDone = new TaskCompletionSource<bool>(); List<MovementData> oldFrames = null;
            Task lateFrames = player.SetMovementDataAsync(avatar, saber, Ready, (file, meta, indices, origin, frames) => {
                oldFrames = frames; return oldFramesDone.Task;
            });
            check(oldFrames != null && player._initActive, "binary read can be suspended independently");
            player.CancelPendingLoad();
            Task latest = player.SetMovementDataAsync(avatar, saber, Ready, Frames);
            while (!latest.IsCompleted) yield return null;
            var published = player._movementData;
            oldFrames.Add(new MovementData()); oldFramesDone.SetResult(true);
            while (!lateFrames.IsCompleted) yield return null;
            check(!lateFrames.IsFaulted && player._init && !player._initActive && ReferenceEquals(player._movementData, published) &&
                published.Count == metadata.recordCount, "late binary result never appends to the replacement data");

            player.CancelPendingLoad();
            temporary = new GameObject("Owned movement lifetime model");
            pending = new TaskCompletionSource<MovementJson>(); records = 0;
            Task destroyed = player.SetMovementDataAsync(temporary, null, _ => pending.Task,
                (file, meta, indices, origin, frames) => { records++; return Frames(file, meta, indices, origin, frames); });
            Object.DestroyImmediate(temporary);
            pending.SetResult(metadata); while (!destroyed.IsCompleted) yield return null;
            check(!destroyed.IsFaulted && !player._init && !player._initActive && records == 0, "destroyed target cancels before Unity tree access");

            Task failed = player.SetMovementDataAsync(avatar, saber, _ => Task.FromException<MovementJson>(new Exception("expected metadata failure")), Frames);
            while (!failed.IsCompleted) yield return null;
            check(failed.IsFaulted && !player._initActive && !player._init, "reader exception releases busy");
            Task retry = player.SetMovementDataAsync(avatar, saber, Ready, Frames); while (!retry.IsCompleted) yield return null;
            check(!retry.IsFaulted && player._init && !player._initActive, "retry after reader failure succeeds");
            CameraMovementController.movementPlayerOptions.movementFileName = path + ".missing";
            Task missing = player.SetMovementDataAsync(avatar, saber, Ready, Frames);
            check(missing.IsCompleted && !player._init && player._loadMovementFileName == null, "missing replacement cannot replay the previous recording");
            CameraMovementController.movementPlayerOptions.movementFileName = path;

            player.CancelPendingLoad();
            temporary = new GameObject("Owned movement child");
            Task ready = player.SetMovementDataAsync(avatar, saber, Ready, Frames); while (!ready.IsCompleted) yield return null;
            player._movementModels[0] = (temporary.transform, 0);
            Object.DestroyImmediate(temporary);
            player.MovementUpdate(1);
            check(player._init && !ready.IsFaulted, "destroyed mapped child is skipped during playback");
            player.CancelPendingLoad();
            Task resumed = player.SetMovementDataAsync(avatar, saber, Ready, Frames); while (!resumed.IsCompleted) yield return null;
            check(!resumed.IsFaulted && player._init && player._loadMovementFileName == path, "cancel invalidates cache and permits reload of the same file");
        }
        finally
        {
            player.CancelPendingLoad();
            options.originXoffset = savedX; options.avatarCameraScale = savedScale; options.deletePattan = savedPattern;
            CameraMovementController.movementPlayerOptions.movementFileName = path;
            if (temporary != null) Object.DestroyImmediate(temporary);
        }
    }
}
