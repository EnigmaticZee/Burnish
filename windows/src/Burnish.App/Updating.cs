using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.App
{
    /// <summary>
    /// Updates the chosen apps one after another. One that needs an answer steps aside until it has it, so a
    /// question about the second app never holds up the other ten.
    /// </summary>
    sealed class Updating : IUpdater
    {
        readonly Updater updater = new Updater(new Pc());
        readonly Dispatcher window = Dispatcher.CurrentDispatcher;

        public PackageDetails DetailsOf(CheckResult result) => updater.DetailsOf(result);

        public async Task RunAsync(UpdateRun run, bool runInstallers, bool keep)
        {
            updater.KeepInstallers = keep;
            var mine = await MyTurn(run);
            try { await RunAll(run, runInstallers); }
            finally { mine?.Dispose(); }
        }

        /// <summary>Waits while the burnish command is updating something. Null when the person stopped first, or when nobody can tell.</summary>
        static async Task<Turn> MyTurn(UpdateRun run)
        {
            while (!run.Stopping)
            {
                try { if (Turn.Take() is Turn mine) return mine; }
                catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { return null; }
                await Task.Delay(500);
            }
            return null;
        }

        async Task RunAll(UpdateRun run, bool runInstallers)
        {
            var turn = new SemaphoreSlim(1);
            var going = new List<Task>();
            foreach (var item in run.Items)
            {
                await turn.WaitAsync();
                if (run.Stopping)
                {
                    turn.Release();
                    item.End(Stage.Skipped, "You stopped before its turn.", "");
                    continue;
                }
                if (run.Selected?.IsAsking != true) run.Selected = item;
                going.Add(One(run, item, runInstallers, turn));
            }
            await Task.WhenAll(going);
        }

        async Task One(UpdateRun run, RunItem item, bool runInstallers, SemaphoreSlim turn)
        {
            Outcome outcome;
            try
            {
                outcome = await Task.Factory.StartNew(() =>
                {
                    try
                    {
                        var follow = new Follow(this, run, item, turn);
                        var done = run.IsUnasked ? updater.RunUnasked(item.App.Result, follow) : item.Back == null ? updater.Run(item.App.Result, runInstallers, follow) : updater.GoBack(item.App.Result, item.Back, runInstallers, follow);
                        Past.Note(item.App.Result, done);
                        return done;
                    }
                    finally { turn.Release(); }
                }, TaskCreationOptions.LongRunning);
            }
            // Whatever goes wrong with one app must not stop the others.
            catch (Exception e) { outcome = new Outcome { Ending = Ending.Refused, Why = "Something went wrong: " + e.Message }; }
            item.IsFinal = !outcome.MayWorkLater;
            item.End(outcome.Ending == Ending.Refused ? Stage.Refused : outcome.Ending == Ending.LeftOut ? Stage.Skipped : Stage.Updated, outcome.Why, outcome.Page);
        }

        /// <summary>Brings what happens to one app to the window's thread.</summary>
        sealed class Follow : IWatcher
        {
            readonly Updating updating;
            readonly UpdateRun run;
            readonly RunItem item;
            readonly SemaphoreSlim turn;
            int shown = -1;

            public Follow(Updating updating, UpdateRun run, RunItem item, SemaphoreSlim turn)
            {
                this.updating = updating;
                this.run = run;
                this.item = item;
                this.turn = turn;
            }

            void Show(Action change) => updating.window.BeginInvoke(change);

            public void Found(string source, string company) => Show(() => { item.From = source; item.Signer = company; item.Refresh(); });

            public void Downloading(long done, long size)
            {
                int percent = size > 0 ? (int)(done * 100 / size) : 0;
                if (percent == shown) return;
                shown = percent;
                Show(() =>
                {
                    item.Megabytes = (int)Math.Ceiling(size / 1048576.0);
                    item.Stage = Stage.Downloading;
                    item.Part = percent / 100.0;
                });
            }

            public void Checking() => Show(() => { item.Part = 1; item.Stage = Stage.Checking; });
            public void Installing() => Show(() => { item.IsUnderWay = true; item.Stage = Stage.Installing; });

            public bool Ask(string question, string yes)
            {
                var answer = new TaskCompletionSource<bool>();
                Show(() => { if (run.Stopping && !item.IsUnderWay) answer.TrySetResult(false); else { item.Ask(question, yes, answer); run.Selected = item; run.Wonder(item); } });
                turn.Release();
                try { return answer.Task.Result; }
                finally { turn.Wait(); }
            }
        }
    }
}
