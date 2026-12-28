partial class App {
    // One request from the shortcut thread through FormClosed. An Escape arriving
    // during a screen copy can win before the UI dequeues either key or mouse-up.
    sealed class PickRequest {
        int state; // pending, cancelled, finished
        internal bool Cancelled=>Volatile.Read(ref state)==1;
        internal bool Cancel()=>Interlocked.CompareExchange(ref state,1,0)==0;
        internal bool Finish()=>Interlocked.Exchange(ref state,2)==0;
    }
    PickRequest selection;
    bool escapeHeld; // shortcut thread only
    PickRequest ReservePicker(){
        var current=Volatile.Read(ref selection);
        if(current!=null)return current;
        var next=new PickRequest();
        return Interlocked.CompareExchange(ref selection,next,null)??next;
    }
    bool EndPicker(PickRequest request){
        bool accepted=request.Finish();
        Interlocked.CompareExchange(ref selection,null,request);
        return accepted;
    }
    bool QueueShortcut(long now,string source,bool backup=false){
        var recording=recorder;
        var request=recording==null?ReservePicker():null;
        try{
            dispatch.BeginInvoke((Action)(()=>{
                if(quitting)return;
                if(backup)backupStatus=Stamp(source);else primaryStatus=Stamp(source);
                // A recording stop must not turn into another capture when delayed.
                if(recording!=null){recording.Stop();return;}
                if(request!=Volatile.Read(ref selection))return;
                if(request.Cancelled||recorder!=null||picker?.IsDisposed==true){
                    if(picker==null||picker.IsDisposed)EndPicker(request);
                    return;
                }
                Trigger(now);
            }));
            return true;
        }catch(InvalidOperationException){
            if(request!=null)EndPicker(request);
            return false;
        }
    }
    bool PickerEscape(bool up){
        // Consume repeats and the matching release, even after restoring an editor.
        if(escapeHeld){if(up)escapeHeld=false;return true;}
        if(up)return false;
        var request=Volatile.Read(ref selection);
        if(request==null||!request.Cancel())return false;
        escapeHeld=true;
        try{
            dispatch.BeginInvoke((Action)(()=>{
                if(!quitting&&request==Volatile.Read(ref selection)&&picker is {IsDisposed:false})
                    picker.CancelSelection();
            }));
        }catch(InvalidOperationException){} // dispatch is shutting down
        return true;
    }
}
