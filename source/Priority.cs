using Grasshopper.Kernel;

namespace QuickShelf
{
    public sealed class QuickShelfPriority : GH_AssemblyPriority
    {
        public override GH_LoadingInstruction PriorityLoad()
        {
            Host.Initialize();
            return GH_LoadingInstruction.Proceed;
        }
    }
}
