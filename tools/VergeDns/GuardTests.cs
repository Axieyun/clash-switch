using System;
using System.IO;
using System.Collections.Generic;
namespace ClashSwitch {
    static class Core {
        internal static string ClashExe;
        internal static readonly string[] DnsEncrypted = {"tls://1.1.1.1","tls://8.8.8.8","tls://1.0.0.1","tls://8.8.4.4"};
        internal static bool online=true;
        internal static string QueryIpOnly(){return online ? "ok" : null;}
    }
    static class VergeRuntime {
        internal static string yaml = "mode: rule\nmixed-port: 7897\ndns:\n  enable: true\n  nameserver:\n  - https://resolver.example/dns-query\n  nameserver-policy:\n    +.example.org:\n    - https://resolver.example/dns-query\nsniffer:\n  enable: true\n  parse-pure-ip: true\n  override-destination: true\n  sniff:\n    TLS:\n      ports: [443]\n    HTTP:\n      ports: [80]\ntun:\n  enable: true\nproxies:\n- name: SG01\n  server: edge.example.org\nproxy-groups:\n- name: Test Group\n  type: select\nrules:\n- MATCH,Test Group\n";
        internal static int pid=10;
        internal static string Image(int id){return null;}
        internal static string ConfigStamp(int id){return id.ToString();}
        internal static string Source(){return yaml;}
        internal static Dictionary<string,object> State(string s,out int id){
            id=pid;return new Dictionary<string,object>{{"mode","rule"},{"mixed-port",7897},{"tun",new Dictionary<string,object>{{"enable",true}}}};
        }
        internal static string Update(string s,string key,Dictionary<string,string> fields){
            if(key=="sniffer" && s=="resolved" && fields.Count==1 && fields["override-destination"]=="false")return "patched";
            if(key!="dns"||fields.Count!=2||fields["enhanced-mode"]!="normal"||fields["nameserver"]!="[\"tls://1.1.1.1#SG01\",\"tls://8.8.8.8#SG01\",\"tls://1.0.0.1#SG01\",\"tls://8.8.4.4#SG01\"]")throw new Exception("wrong patch");
            return "resolved";
        }
        internal static List<string> sent=new List<string>();
        internal static void Request(string s,string patch,out int confirmed,int expected){
            if(pid!=expected) throw new Exception("wrong target");confirmed=pid;sent.Add(patch);
        }
    }
    static class DnsLeakProbe {
        internal class Resolver {internal bool IsCn;}
        internal class Result {internal bool Conclusive,Leaked,CoreClean;internal string Detail="",Counts="";internal string UserIp="1.1.1.1",UserCc="hk";internal List<Resolver> Resolvers=new List<Resolver>();}
        internal static Queue<string> seq=new Queue<string>();
        internal static Result Run(Action<string> log,int rounds){
            if(rounds!=8)throw new Exception("wrong rounds");
            var x=seq.Dequeue();if(x=="race")VergeRuntime.pid++;
            if(x=="off")DnsGuard.Enabled=false;
            return new Result{CoreClean=x=="web",Leaked=x!="clean",Conclusive=x!="unknown"};
        }
    }
    class GuardTests {
        static void Assert(bool ok,string label){ if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label); }
        static bool Run(params string[] inputs){
            DnsLeakProbe.seq=new Queue<string>(inputs);
            VergeRuntime.sent.Clear();
            return DnsGuard.Check(true,s=>{});
        }
        static void Main(){
            DnsGuard.Home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-"+Guid.NewGuid().ToString("N"));
            var watch=new DnsGuard.Watcher();
            DateTime t=DateTime.UtcNow; int runs=0;
            Func<bool> tick=()=>{runs++;return true;};
            watch.Tick(null,t,tick);
            watch.Tick("host1/kernel1",t,tick);
            watch.Tick("host1/kernel1",t.AddSeconds(2),tick);
            Assert(runs==0,"waits for launch");
            watch.Tick("host1/kernel1",t.AddSeconds(10),tick);
            watch.Tick("host1/kernel1",t.AddHours(1),tick);
            Assert(runs==1,"single run per launch");
            watch.Tick("host2/kernel2",t.AddHours(2),tick);
            watch.Tick("host2/kernel2",t.AddHours(2).AddSeconds(9),tick);
            Assert(runs==2,"Verge restart");
            watch.Tick("host2/kernel3",t.AddHours(3),tick);
            watch.Tick("host2/kernel3",t.AddHours(3).AddSeconds(9),tick);
            Assert(runs==3,"kernel restart");
            runs=0;
            for(int i=0;i<8;i++)watch.Tick("retry",t.AddMinutes(5*i),()=>{runs++;return false;});
            Assert(runs==3,"limited retries");
            Assert(Run("clean")&&VergeRuntime.sent.Count==0,"no writes on clean");
            Assert(!Run("unknown")&&VergeRuntime.sent.Count==0,"no writes on uncertain");
            Assert(!Run("race")&&VergeRuntime.sent.Count==0,"abort on changed kernel");
            Assert(!Run("off")&&VergeRuntime.sent.Count==0,"disable during detection");
            DnsGuard.Enabled=true;
            var original=VergeRuntime.yaml;
            VergeRuntime.yaml=original.Replace("edge.example.org","other.test");
            Assert(!Run("leak")&&VergeRuntime.sent.Count==0,"no change if node policy missing");
            VergeRuntime.yaml=original.Replace("parse-pure-ip: true","parse-pure-ip: false");
            Assert(!Run("leak")&&VergeRuntime.sent.Count==0,"skip if domain rule matching unavailable");
            VergeRuntime.yaml=original.Replace("SG01","HK01");
            Assert(!Run("leak")&&VergeRuntime.sent.Count==0,"leave unchanged when no Singapore node");
            VergeRuntime.yaml=original;
            Assert(Run("leak","clean")&&VergeRuntime.sent.Count==1&&VergeRuntime.sent[0]=="patched"&&DnsLeakProbe.seq.Count==0,"repair and retest");
            Assert(DnsGuard.Applied(VergeRuntime.pid.ToString()) && !DnsGuard.Applied((VergeRuntime.pid+1).ToString()),"DoT stamp scoped to kernel");
            Assert(!Run("web")&&VergeRuntime.sent.Count==0,"report residual web failure without reloading verified DNS");
            Core.online=false;
            Assert(!Run("leak")&&VergeRuntime.sent.Count==2&&VergeRuntime.sent[1]==original&&!DnsGuard.Applied(VergeRuntime.pid.ToString()),"rollback on connectivity loss");
        }
    }
}
