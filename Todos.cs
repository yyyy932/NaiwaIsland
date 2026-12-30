using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
sealed partial class NaiwaIsland {
    IslandPage todos;
    ListBox tasks;
    Label taskHint;
    Button toggleDone;
    int taskFilter;
    readonly string[] taskTabs={"全部","未完成","已完成"};
    Plan NewTodo(string text){
        return new Plan{kind="待办",title=text.Trim(),room="",noDeadline=true,silent=true,
            start=DateTime.Now.AddHours(1),until=DateTime.Today.AddDays(112),lead=10};
    }
    void OpenTodos(){
        if(todos!=null&&!todos.IsDisposed){todos.Activate();RefreshTodos();return;}
        var f=todos=NewPage("日程清单",405,ToolIcon.Todo);
        taskFilter=0;
        var entry=Add(f,new TextBox{AccessibleName="添加事项",MaxLength=80},17,18,287,30);
        Action quick=delegate{
            if(string.IsNullOrWhiteSpace(entry.Text)){entry.Focus();taskHint.Text="先输入一件要做的事";return;}
            var task=NewTodo(entry.Text);
            if(taskFilter==2)taskFilter=0;
            if(ChangePlan(null,task)){
                entry.Clear();tasks.SelectedItem=task;entry.Focus();
            }
        };
        ActionButton(f,"添加",314,13,88,quick);
        entry.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;quick();}};
        for(int i=0;i<3;i++){
            int index=i;
            ActionButton(f,taskTabs[i],16+i*132,63,124,delegate{taskFilter=index;RefreshTodos();});
        }
        taskHint=Caption(f,"",17,106,386,32,true);
        tasks=Add(f,new QuietList{EmptyMessage="没有符合条件的事项",BackColor=secondary,ForeColor=foreground,BorderStyle=BorderStyle.None,
            IntegralHeight=false,HorizontalScrollbar=true,FormattingEnabled=true},16,145,388,189);
        tasks.Format+=delegate(object sender,ListControlConvertEventArgs e){e.Value=((Plan)e.ListItem).Line(DateTime.Now);};
        Action detail=delegate{var item=tasks.SelectedItem as Plan;if(item!=null)EditTodo(item);};
        tasks.DoubleClick+=delegate{detail();};
        tasks.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;detail();}};
        ActionButton(f,"详情",16,351,116,detail);
        toggleDone=ActionButton(f,"完成",143,351,130,delegate{
            var task=tasks.SelectedItem as Plan;if(task==null)return;
            var changed=task.Copy();changed.done=!changed.done;
            if(ChangePlan(task,changed)&&tasks.Items.Contains(changed))tasks.SelectedItem=changed;
        });
        ActionButton(f,"删除",284,351,118,delegate{
            var task=tasks.SelectedItem as Plan;if(task==null)return;
            var ask=NewPage("删除事项",146,ToolIcon.Todo);
            Caption(ask,"确定删除「"+task.title+"」"+(task.weekly?"及其重复安排":"")+"？",18,10,384,62);
            ActionButton(ask,"取消",175,90,105,ask.Close);
            ActionButton(ask,"确认删除",292,90,110,delegate{if(ChangePlan(task,null))ask.Close();});
            Present(ask,true);
        });
        tasks.SelectedIndexChanged+=delegate{
            var selected=tasks.SelectedItem as Plan;
            toggleDone.Text=selected!=null&&selected.done?"恢复":"完成";
        };
        f.VisibleChanged+=delegate{if(f.Visible)entry.Focus();};
        RefreshTodos();Present(f);
    }
    void RefreshTodos(){
        if(todos==null||todos.IsDisposed)return;
        var now=DateTime.Now;
        var all=plans.Where(InChecklist).ToList();
        var visible=all.Where(p=>taskFilter==0||p.done==(taskFilter==2))
            .OrderBy(p=>p.done).ThenBy(p=>p.noDeadline?DateTime.MaxValue:p.Next(now)).ToArray();
        var selected=tasks.SelectedItem;
        tasks.BeginUpdate();tasks.Items.Clear();tasks.Items.AddRange(visible);
        if(selected!=null&&tasks.Items.Contains(selected))tasks.SelectedItem=selected;
        else if(visible.Length>0)tasks.SelectedIndex=0;
        UpdateExtent(tasks);tasks.EndUpdate();
        foreach(var b in todos.Controls.OfType<Button>()){
            int i=Array.IndexOf(taskTabs,b.Text);
            if(i>=0)SelectPill(b,i==taskFilter);
            else if(b.Text!="添加")b.Enabled=visible.Length>0;
        }
        taskHint.Text=planFault?"本地数据异常，已保护原文件":all.Count==0?"输入事项后按回车添加，无需设置时间":
            all.Count(x=>!x.done)+" 项未完成   ·   "+all.Count(x=>x.done)+" 项已完成   ·   双击编辑";
    }
    void EditTodo(Plan original){
        var p=original==null?NewTodo(""):original.Copy();
        var f=NewPage(original==null?"新增事项":"事项详情",445,ToolIcon.Todo);
        Caption(f,"事项",18,14,78,32,true);
        var title=Add(f,new TextBox{AccessibleName="事项",Text=p.title,MaxLength=80},98,18,301,30);
        Caption(f,"备注",18,62,78,32);
        var memo=Add(f,new TextBox{AccessibleName="备注",Text=p.room,MaxLength=300},98,66,301,30);
        var deadline=Add(f,new IslandToggle{Text="设置时间",Checked=!p.noDeadline},18,113,138,32);
        var time=Add(f,new DateChoice{AccessibleName="事项时间",MaxDate=new DateTime(9900,12,31),Value=p.start,
            Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd  HH:mm"},159,115,240,32);
        var remind=Add(f,new IslandToggle{Text="提前提醒",Checked=!p.silent},18,166,138,32);
        var lead=Add(f,new StepInput{AccessibleName="提前提醒分钟",Maximum=10080,Value=p.lead},159,169,90,30);
        Caption(f,"分钟，0 表示准点",256,166,150,32);
        var repeat=Add(f,new IslandToggle{Text="每周重复至",Checked=p.weekly},18,220,152,32);
        var end=Add(f,new DateChoice{AccessibleName="重复截止日期",MaxDate=new DateTime(9900,12,31),Value=p.until.Year<1900||p.until.Year>9900?p.start.Date:p.until,Format=DateTimePickerFormat.Short},177,222,222,30);
        Caption(f,"持续分钟",18,269,130,32);
        var span=Add(f,new StepInput{AccessibleName="持续分钟",Maximum=1440,Value=p.minutes},159,271,90,30);
        Caption(f,"0 表示仅设时间",256,269,150,32);
        var hint=Caption(f,"",18,314,382,51);
        EventHandler sync=delegate{
            span.Enabled=time.Enabled=repeat.Enabled=remind.Enabled=deadline.Checked;
            end.Enabled=deadline.Checked&&repeat.Checked;
            lead.Enabled=deadline.Checked&&remind.Checked;
            hint.ForeColor=Ink.Sub;hint.Text=!deadline.Checked?"未设时间，保留到你完成或删除为止。":
                repeat.Checked?"完成或删除会影响整个重复系列。":"可单独开启提醒，也可以只安排时间。";
        };
        deadline.CheckedChanged+=sync;repeat.CheckedChanged+=sync;remind.CheckedChanged+=sync;sync(null,EventArgs.Empty);
        ActionButton(f,"取消",179,389,100,f.Close);
        f.AcceptButton=ActionButton(f,"保存",291,389,109,delegate{
            if(string.IsNullOrWhiteSpace(title.Text)){hint.Text="请填写事项";return;}
            if(deadline.Checked&&repeat.Checked&&end.Value.Date<time.Value.Date){hint.Text="请检查重复截止日期";return;}
            var next=time.Value.Date.AddHours(time.Value.Hour).AddMinutes(time.Value.Minute);
            if(next!=p.start||lead.Value!=p.lead||p.silent==remind.Checked||p.noDeadline==deadline.Checked)p.notified=DateTime.MinValue;
            p.title=title.Text.Trim();p.room=memo.Text.Trim();p.noDeadline=!deadline.Checked;
            p.silent=p.noDeadline||!remind.Checked;p.weekly=deadline.Checked&&repeat.Checked;
            p.minutes=p.noDeadline?0:(int)span.Value;p.kind=p.minutes>0?"日程":"待办";
            p.start=next;p.until=end.Value.Date;p.lead=(int)lead.Value;
            if(ChangePlan(original,p)){if(tasks.Items.Contains(p))tasks.SelectedItem=p;f.Close();}
        });
        Present(f,true);title.Focus();
    }
}
