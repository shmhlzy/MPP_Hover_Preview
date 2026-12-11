using System;
using System.Runtime.InteropServices;

namespace TrackpadForceClick
{
    internal static class ExplorerIdentityChecks
    {
        private sealed class FaultingNamespace
        {
            public object Folder { get { return this; } }
            public object Self { get { throw new COMException("Optional namespace path is unavailable."); } }
        }

        internal static int Run()
        {
            const string oldPath = @"C:\first\same.txt";
            const string hitPath = @"C:\second\same.txt";
            if (ShellSelection.ConfirmsExplorerHit(1,false,true,"same","same",oldPath) ||
                ShellSelection.ConfirmsExplorerHit(1,true,false,"same","same",oldPath))
                throw new InvalidOperationException("Selection must cover the physical row throughout the native lookup.");
            if (!ShellSelection.ConfirmsExplorerHit(1,true,true,"same","same",hitPath) ||
                !ShellSelection.ConfirmsExplorerHit(1,true,true,"same.txt","same",hitPath))
                throw new InvalidOperationException("An already-selected result is usable on a repeat press.");
            if (ShellSelection.ConfirmsExplorerHit(2,true,true,"same","same",oldPath) ||
                ShellSelection.ConfirmsExplorerHit(1,true,true,"different","same",hitPath) ||
                ShellSelection.ConfirmsExplorerHit(1,true,true,"same","same",null))
                throw new InvalidOperationException("A unique matching native selection must accompany the hit.");
            if (ShellSelection.IsExplorerFileSystemFolder("search-ms:query=same") ||
                ShellSelection.IsExplorerFileSystemFolder("::{1234}") ||
                !ShellSelection.IsExplorerFileSystemFolder(@"C:\first") ||
                !ShellSelection.IsExplorerFileSystemFolder(@"\\server\share"))
                throw new InvalidOperationException("Virtual result rows cannot be mapped by their display index.");
            if (ShellSelection.ExplorerViewOrderIndex("第 4 个项目(共 51 个)", 51) != 3 ||
                ShellSelection.ExplorerViewOrderIndex("item 17 of 51", 51) != 16 ||
                ShellSelection.ExplorerViewOrderIndex("51 Einträge, Element 17", 51) != 16 ||
                ShellSelection.ExplorerViewOrderIndex("item 1,207 of 2,020", 2020) != 1206 ||
                ShellSelection.ExplorerViewOrderIndex("العنصر ٣ من ٥", 5) != 2 ||
                ShellSelection.ExplorerViewOrderIndex("第 4 项(共 7 项)，来自账户 user2026", 7) != 3)
                throw new InvalidOperationException("ItemsView position must use the full view order across groups.");
            if (ShellSelection.ExplorerViewOrderIndex("第 1 个项目(共 9 个)", 51) != -1 ||
                ShellSelection.ExplorerViewOrderIndex("item 0 of 5", 5) != -1 ||
                ShellSelection.ExplorerViewOrderIndex("item 6 of 5", 5) != -1 ||
                ShellSelection.ExplorerViewOrderIndex("item 1 of 5,203 29", 5203) != -1 ||
                ShellSelection.ExplorerViewOrderIndex(string.Empty, 5) != -1)
                throw new InvalidOperationException("An incomplete, stale, or mismatched view position must be ignored.");
            if (ShellSelection.ExplorerFolderPath(new FaultingNamespace()) != null ||
                ShellSelection.ExplorerFolderPath(new object()) != null)
                throw new InvalidOperationException("A provider may omit Folder.Self without invalidating its native selection.");
            var file = ShellPreviewItem.FromShellMetadata("same",oldPath,oldPath,false);
            if (!ShellSelection.CanPreviewUnchangedRename("same",file) ||
                ShellSelection.CanPreviewUnchangedRename("Same",file) ||
                ShellSelection.CanPreviewUnchangedRename("same.txt",file) ||
                ShellSelection.CanPreviewUnchangedRename("",file) ||
                ShellSelection.CanPreviewUnchangedRename("same",ShellPreviewItem.FromNames("same",null,"shell:Desktop")))
                throw new InvalidOperationException("A rename can only use its exact original display name and verified path.");
            if (Native.IsTextFocusClass("DirectUIHWND",false) || !Native.IsTextFocusClass("DirectUIHWND",true) ||
                !Native.IsTextFocusClass("Edit",false) || !Native.IsTextFocusClass("Windows.UI.Input.InputSite.WindowClass",false))
                throw new InvalidOperationException("The accessibility Edit node alone must not stand in for actual text focus.");
            return 33;
        }
    }
}
