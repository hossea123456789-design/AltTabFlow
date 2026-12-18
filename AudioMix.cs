using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

// One 20 ms PCM block per request. Silent loopback devices can stop producing packets.
sealed class AudioMix:IDisposable {
    readonly List<WasapiCapture> devices=new();
    readonly List<ISampleProvider> inputs=new();
    readonly List<IDisposable> resources=new();
    readonly float[] scratch=new float[1920];
    readonly float[] mix=new float[1920];
    volatile Exception error;
    volatile bool disposed;
    public AudioMix(bool system,bool microphone){
        try{
            if(system)Add(new WasapiLoopbackCapture());
            if(microphone){
                var list=new MMDeviceEnumerator();resources.Add(list);
                var mic=list.GetDefaultAudioEndpoint(DataFlow.Capture,Role.Multimedia);resources.Add(mic);
                Add(new WasapiCapture(mic));
            }
        }catch{Dispose();throw;}
    }
    void Add(WasapiCapture device){
        devices.Add(device);
        var format=device.WaveFormat;
        var queue=new BufferedWaveProvider(format){ReadFully=true,DiscardOnBufferOverflow=true,BufferDuration=TimeSpan.FromMilliseconds(500)};
        ISampleProvider samples=queue.ToSampleProvider();
        if(format.Channels==1)samples=new MonoToStereoSampleProvider(samples);
        else if(format.Channels>2)samples=new MultiplexingSampleProvider(new[]{samples},2);
        if(format.SampleRate!=48000)samples=new WdlResamplingSampleProvider(samples,48000);
        inputs.Add(samples);
        device.DataAvailable+=(_,e)=>queue.AddSamples(e.Buffer,0,e.BytesRecorded);
        device.RecordingStopped+=(_,e)=>{if(!disposed)error=e.Exception??new IOException("오디오 장치 연결이 끊겼습니다.");};
    }
    public void Start(){foreach(var d in devices)d.StartRecording();}
    public byte[] Next(){
        if(error!=null)throw error;
        Array.Clear(mix);
        foreach(var input in inputs){
            int n=input.Read(scratch,0,scratch.Length);
            for(int i=0;i<n;i++)mix[i]+=scratch[i];
        }
        var pcm=new byte[mix.Length*2];
        for(int i=0;i<mix.Length;i++)
            BitConverter.TryWriteBytes(pcm.AsSpan(i*2,2),(short)(Math.Clamp(mix[i],-1f,1f)*32767));
        return pcm;
    }
    public void Dispose(){
        disposed=true;
        foreach(var d in devices)d.Dispose();
        for(int i=resources.Count-1;i>=0;i--)resources[i].Dispose();
    }
}
