using System.Diagnostics;
using System.Windows.Threading;
namespace SkillManager;
sealed partial class Main {
    async Task Bench(string folder){
        var log=new List<string>();
        int count=All.Count;
        async Task Measure(string label,Action<int> f){
            List<long> ms=[];
            for(int i=0;i<5;i++){
                var sw=Stopwatch.StartNew();f(i);UpdateLayout();
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                ms.Add(sw.ElapsedMilliseconds);
            }
            log.Add(label+" median="+ms.Order().ElementAt(2)+"ms trials="+string.Join(",",ms));
        }
        log.Add("rows="+count+" realized checkboxes="+Controls<CheckBox>(rows).Count());
        await Measure("filter",i=>{search=i%2==0?"a":"";RenderRows();});
        search="";
        await Measure("toggleAll",i=>{foreach(var e in All)e.Pick=i%2==0;RenderRows(true);});
        All.ForEach(e=>e.Pick=false);
        await Measure("navigate",i=>Nav(i%2==0?0:2));
        File.WriteAllLines(Path.Combine(folder,"performance.txt"),log);
    }
}
