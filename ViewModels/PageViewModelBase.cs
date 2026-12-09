using CommunityToolkit.Mvvm.ComponentModel;
using JZNB.AOI.InitDB.Services;

namespace JZNB.AOI.InitDB.ViewModels
{
    /// <summary>
    /// 子功能页 ViewModel 基类
    /// </summary>
    public abstract partial class PageViewModelBase : ObservableObject
    {
        public DeployWorkspaceState Workspace { get; }
        public string PageTitle { get; }
        public string PageSubtitle { get; }

        protected PageViewModelBase(DeployWorkspaceState workspace, string pageTitle, string pageSubtitle)
        {
            Workspace = workspace;
            PageTitle = pageTitle;
            PageSubtitle = pageSubtitle;
        }
    }
}
