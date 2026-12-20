using CapriceForever.Core.Host;

namespace CapriceForever.Desktop.Scripts;

public partial class CheatScript
{
    /// <summary>A command of the script (TCheatAction).</summary>
    public abstract class Action
    {
        public string Label;
        public int Line;
        public string Text;
        public virtual void Start(CpcMachine m, CheatScript s)
        {
        }
        public virtual void Execute(CpcMachine m, CheatScript s)
        {
        }
        public virtual bool IsFinished => true;
        public virtual bool Terminates => false;
        /// <summary>Label to jump to (null: the next command).</summary>
        public virtual string Next => null;
    }
}
