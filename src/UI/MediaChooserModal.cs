namespace Baiye.SelectiveMembrane
{
    // Only the chooser captures Escape. The side screen keeps ownership of its draft.
    public sealed class MediaChooserModal : KModalScreen
    {
        internal System.Action Cancel, Dismissed;
        public override void OnKeyDown(KButtonEvent e)
        {
            if(!e.Consumed && e.IsAction(global::Action.Escape))
            {
                e.Consumed=true;
                Cancel?.Invoke();
                return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnDeactivate()
        {
            var close=Dismissed; Cancel=null; Dismissed=null;
            base.OnDeactivate();
            close?.Invoke();
        }
    }
}
