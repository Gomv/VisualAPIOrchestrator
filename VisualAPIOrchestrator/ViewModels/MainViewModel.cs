using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Generic;
using VisualAPIOrchestrator.Model;

namespace VisualAPIOrchestrator.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial List<Node> LstNode { get; set; } = new List<Node>() { new NodeValue() { Name = "Переменная" }, 
                                                                         new NodeRest() { Name = "API" }, 
                                                                         new NodeIf() { Name = "Условие" }};

}
