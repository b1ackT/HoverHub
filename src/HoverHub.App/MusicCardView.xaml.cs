using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace HoverHub.App;

public enum MusicCardLayout {Compact,Preview,Expanded}
public partial class MusicCardView : UserControl
{
    public static readonly DependencyProperty LayoutModeProperty=DependencyProperty.Register(nameof(LayoutMode),typeof(MusicCardLayout),typeof(MusicCardView),new PropertyMetadata(MusicCardLayout.Preview,(d,_)=>((MusicCardView)d).ApplyLayout()));
    public static readonly DependencyProperty ExpandCommandProperty=DependencyProperty.Register(nameof(ExpandCommand),typeof(ICommand),typeof(MusicCardView),new PropertyMetadata(null,(d,_)=>((MusicCardView)d).ApplyLayout()));
    public static readonly DependencyProperty OpenMainCommandProperty=DependencyProperty.Register(nameof(OpenMainCommand),typeof(ICommand),typeof(MusicCardView),new PropertyMetadata(null,(d,_)=>((MusicCardView)d).ApplyLayout()));
    public ICommand? OpenMainCommand{get=>(ICommand?)GetValue(OpenMainCommandProperty);set=>SetValue(OpenMainCommandProperty,value);}
    public MusicCardLayout LayoutMode{get=>(MusicCardLayout)GetValue(LayoutModeProperty);set=>SetValue(LayoutModeProperty,value);}
    public ICommand? ExpandCommand{get=>(ICommand?)GetValue(ExpandCommandProperty);set=>SetValue(ExpandCommandProperty,value);}
    public static readonly DependencyProperty SessionChoicesProperty=DependencyProperty.Register(nameof(SessionChoices),typeof(System.Collections.IEnumerable),typeof(MusicCardView),new PropertyMetadata(null,(d,_)=>((MusicCardView)d).ApplyLayout()));
    public static readonly DependencyProperty SelectedSessionIdProperty=DependencyProperty.Register(nameof(SelectedSessionId),typeof(string),typeof(MusicCardView),new PropertyMetadata(""));
    public static readonly DependencyProperty SelectSessionCommandProperty=DependencyProperty.Register(nameof(SelectSessionCommand),typeof(ICommand),typeof(MusicCardView),new PropertyMetadata(null,(d,_)=>((MusicCardView)d).ApplyLayout()));
    public System.Collections.IEnumerable? SessionChoices{get=>(System.Collections.IEnumerable?)GetValue(SessionChoicesProperty);set=>SetValue(SessionChoicesProperty,value);}
    public string SelectedSessionId{get=>(string)GetValue(SelectedSessionIdProperty);set=>SetValue(SelectedSessionIdProperty,value);}
    public ICommand? SelectSessionCommand{get=>(ICommand?)GetValue(SelectSessionCommandProperty);set=>SetValue(SelectSessionCommandProperty,value);}
    private void MediaSourceChanged(object sender,SelectionChangedEventArgs e)
    {
        if(!IsLoaded || !SessionPicker.IsDropDownOpen && !SessionPicker.IsKeyboardFocusWithin || SessionPicker.SelectedValue is not string id || id==SelectedSessionId)return;
        if(SelectSessionCommand?.CanExecute(id)==true)SelectSessionCommand.Execute(id);
    }
    internal bool AllowMotion{get;set;}=true;
    private ImageSource? lastArtwork;
    private long artworkGeneration;
    public MusicCardView(){InitializeComponent();FallbackIcon.Source=AmbientDesign.IconSource("music-note");ApplyLayout();}
    protected override Size MeasureOverride(Size constraint)
    {
        // First detached/hidden measurement may precede WPF's deferred binding transfer.
        // Preserve the bindings while synchronizing layout-affecting values from the VM.
        if(DataContext is MediaSessionViewModel model)
        {
            SourceText.SetCurrentValue(TextBlock.TextProperty,model.Source);
            TitleText.SetCurrentValue(TextBlock.TextProperty,model.Title);
            ArtistText.SetCurrentValue(TextBlock.TextProperty,model.Artist);
            ProgressSection.SetCurrentValue(VisibilityProperty,model.HasProgress?Visibility.Visible:Visibility.Collapsed);
            ControlMessageText.SetCurrentValue(VisibilityProperty,model.HasControlMessage?Visibility.Visible:Visibility.Collapsed);
        }
        SessionPicker.GetBindingExpression(ItemsControl.ItemsSourceProperty)?.UpdateTarget();
        SessionPicker.GetBindingExpression(System.Windows.Controls.Primitives.Selector.SelectedValueProperty)?.UpdateTarget();
        return base.MeasureOverride(constraint);
    }
    private void ApplyLayout()
    {
        if(Header==null)return;
        bool compact=LayoutMode==MusicCardLayout.Compact,expanded=LayoutMode==MusicCardLayout.Expanded;
        Header.Height=compact?28:46;CoverBox.Width=CoverBox.Height=compact?28:40;CoverColumn.Width=new(compact?36:50);
        CoverBox.Clip=new RectangleGeometry(new Rect(0,0,CoverBox.Width,CoverBox.Height),8,8);TitleText.FontSize=compact?12:13;
        SourceText.Visibility=ArtistText.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        Details.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
        SessionPicker.Visibility=expanded && SelectSessionCommand!=null?Visibility.Visible:Visibility.Collapsed;
        ExpandButton.Visibility=ExpandCommand==null?Visibility.Collapsed:Visibility.Visible;
        MainButton.Visibility=OpenMainCommand==null?Visibility.Collapsed:Visibility.Visible;
        ActionsColumn.Width=new(32+(ExpandCommand==null?0:32)+(OpenMainCommand==null?0:32));
        ExpandGlyph.Data=Geometry.Parse(expanded?"M 3,11 L 8,6 L 13,11":"M 3,6 L 8,11 L 13,6");ExpandButton.ToolTip=expanded?"收起音乐详情":"展开音乐详情";
        System.Windows.Automation.AutomationProperties.SetName(ExpandButton,ExpandButton.ToolTip.ToString());
    }
    private void ArtworkTargetUpdated(object sender,DataTransferEventArgs e)
    {
        if(ArtworkImage==null || ReferenceEquals(lastArtwork,ArtworkImage.Source))return;
        long version=++artworkGeneration;var previous=lastArtwork;lastArtwork=ArtworkImage.Source;
        OutgoingArtwork.BeginAnimation(OpacityProperty,null);OutgoingArtwork.Source=previous;OutgoingArtwork.Opacity=1;
        ArtworkImage.BeginAnimation(OpacityProperty,null);ArtworkImage.Opacity=1;
        if(!AllowMotion || !SystemParameters.ClientAreaAnimation){OutgoingArtwork.Source=null;return;}
        var duration=TimeSpan.FromMilliseconds(AmbientDesign.Time("crossfade"));
        if(previous==null){OutgoingArtwork.Source=null;ArtworkImage.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,duration));return;}
        var fade=new DoubleAnimation(1,0,duration);fade.Completed+=(_,_)=>{if(version==artworkGeneration)OutgoingArtwork.Source=null;};OutgoingArtwork.BeginAnimation(OpacityProperty,fade);
        ArtworkImage.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,duration));
    }
}
