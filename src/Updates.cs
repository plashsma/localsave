using System;
using System.IO;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal sealed class UpdateRelease {
    internal Version Version;
    internal string Url;
    internal string Notes;
    internal bool Preview;
    internal string InstallerUrl, InstallerName, Digest;
}
internal static class Updates {
    internal const string ReleasesUrl="https://github.com/plashsma/localsave/releases";
    internal static bool Due(string lastCheck,DateTime now) {
        DateTime previous;
        return !DateTime.TryParse(lastCheck,System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.RoundtripKind,out previous)
            || previous.ToUniversalTime()>now || now-previous.ToUniversalTime()>=TimeSpan.FromHours(24);
    }
    internal static UpdateRelease Parse(string json,Version current,bool previews) {
        if(json==null || json.Length>524288) throw new InvalidDataException("Update response is too large.");
        JavaScriptSerializer serializer=new JavaScriptSerializer {MaxJsonLength=524288,RecursionLimit=32};
        object[] list=serializer.DeserializeObject(json) as object[];
        if(list==null) throw new InvalidDataException("Invalid release response.");
        UpdateRelease best=null;
        foreach(object item in list) {
            Dictionary<string,object> data=item as Dictionary<string,object>;
            if(data==null || !data.ContainsKey("draft") || !data.ContainsKey("prerelease") || !data.ContainsKey("tag_name") || !data.ContainsKey("html_url")) continue;
            if(!(data["draft"] is bool) || !(data["prerelease"] is bool) || (bool)data["draft"] || (!previews && (bool)data["prerelease"])) continue;
            string tag=data["tag_name"] as string,url=data["html_url"] as string; Version version;
            if(String.IsNullOrEmpty(tag) || tag.Length>40 || !tag.StartsWith("v",StringComparison.Ordinal) || !Version.TryParse(tag.Substring(1),out version)) continue;
            // Never open an arbitrary URL supplied by the release response.
            if(url!="https://github.com/plashsma/localsave/releases/tag/"+tag) continue;
            Version normalized=new Version(version.Major,version.Minor,Math.Max(0,version.Build));
            Version installed=new Version(current.Major,current.Minor,Math.Max(0,current.Build));
            if(normalized<=installed || (best!=null && normalized<=best.Version)) continue;
            object body;
            string notes=data.TryGetValue("body",out body)?body as string:null;
            if(notes!=null && notes.Length>12000) notes=notes.Substring(0,12000)+"\n\nMore changes are listed on GitHub.";
            best=new UpdateRelease {Version=normalized,Url=url,Notes=notes,Preview=(bool)data["prerelease"]};
            object assets;
            if(data.TryGetValue("assets",out assets)) FindInstaller(best,tag,assets as object[]);
        }
        return best;
    }
    static void FindInstaller(UpdateRelease release,string tag,object[] assets) {
        if(assets==null) return;
        string name="LocalSave-Setup-"+release.Version+".exe";
        string url=ReleasesUrl+"/download/"+tag+"/"+name;
        foreach(object item in assets) {
            Dictionary<string,object> asset=item as Dictionary<string,object>;
            object assetName, download, digest;
            if(asset==null || !asset.TryGetValue("name",out assetName) || (assetName as string)!=name ||
                !asset.TryGetValue("browser_download_url",out download) || (download as string)!=url ||
                !asset.TryGetValue("digest",out digest)) continue;
            string hash=digest as string;
            if(hash==null || !Regex.IsMatch(hash,@"\Asha256:[a-fA-F0-9]{64}\z")) continue;
            release.InstallerName=name;
            release.InstallerUrl=url;
            release.Digest=hash.Substring(7);
            return;
        }
    }
    internal static bool AllowedDownloadRedirect(Uri uri) {
        return uri!=null && uri.IsAbsoluteUri && uri.Scheme==Uri.UriSchemeHttps && uri.IsDefaultPort &&
            uri.UserInfo.Length==0 && (uri.Host=="release-assets.githubusercontent.com" ||
            uri.Host=="objects.githubusercontent.com");
    }
    internal static void VerifyInstaller(byte[] bytes,string digest) {
        using(SHA256 hash=SHA256.Create()) {
            string actual=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
            if(!String.Equals(actual,digest,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The installer checksum did not match GitHub.");
        }
    }
    internal static string Download(UpdateRelease release) {
        const int limit=32*1024*1024;
        Uri url=new Uri(release.InstallerUrl);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        for(int redirects=0;redirects<=3;redirects++) {
            HttpWebRequest request=(HttpWebRequest)WebRequest.Create(url);
            request.UserAgent="LocalSave-update-download";
            request.Timeout=15000;
            request.ReadWriteTimeout=15000;
            request.AllowAutoRedirect=false;
            using(HttpWebResponse response=(HttpWebResponse)request.GetResponse()) {
                int status=(int)response.StatusCode;
                if(status==301 || status==302 || status==303 || status==307 || status==308) {
                    Uri next;
                    if(!Uri.TryCreate(url,response.Headers["Location"],out next) || !AllowedDownloadRedirect(next))
                        throw new InvalidDataException("Unexpected installer download server.");
                    url=next;
                    continue;
                }
                if(status!=200 || response.ContentLength>limit)
                    throw new InvalidDataException("Invalid installer response.");
                using(Stream stream=response.GetResponseStream()) using(MemoryStream buffer=new MemoryStream()) {
                    byte[] block=new byte[8192];
                    int count;
                    while((count=stream.Read(block,0,block.Length))>0) {
                        if(buffer.Length+count>limit || timer.Elapsed>TimeSpan.FromMinutes(2))
                            throw new IOException("Installer download exceeded its size or time limit.");
                        buffer.Write(block,0,count);
                    }
                    byte[] bytes=buffer.ToArray();
                    VerifyInstaller(bytes,release.Digest);
                    Store.CheckStorage();
                    string folder=Path.Combine(Store.DirectoryPath,"Update-"+Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(folder);
                    string installer=Path.Combine(folder,release.InstallerName);
                    string temporary=installer+".download";
                    try {
                        using(FileStream output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write)) output.Write(bytes,0,bytes.Length);
                        // Keep Windows' Internet-zone warning behavior for downloaded installers.
                        File.WriteAllText(temporary+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
                        File.Move(temporary,installer);
                        return installer;
                    } finally {
                        if(File.Exists(temporary)) File.Delete(temporary);
                    }
                }
            }
        }
        throw new IOException("Too many installer download redirects.");
    }
    internal static UpdateRelease Check(Version current,bool previews) {
        // Older compiler target defaults can negotiate obsolete protocols even on Framework 4.8.
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        HttpWebRequest request=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/plashsma/localsave/releases?per_page=20");
        request.UserAgent="LocalSave-update-check";request.Accept="application/vnd.github+json";
        request.Timeout=10000;request.ReadWriteTimeout=10000;request.AllowAutoRedirect=false;
        using(HttpWebResponse response=(HttpWebResponse)request.GetResponse()) {
            if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>524288) throw new InvalidDataException("Invalid update response.");
            using(Stream stream=response.GetResponseStream()) using(MemoryStream buffer=new MemoryStream()) {
                System.Diagnostics.Stopwatch deadline=System.Diagnostics.Stopwatch.StartNew();
                byte[] block=new byte[4096];int count;
                while((count=stream.Read(block,0,block.Length))>0) {
                    if(deadline.Elapsed>TimeSpan.FromSeconds(20)) throw new TimeoutException("Update check timed out.");
                    if(buffer.Length+count>524288) throw new InvalidDataException("Update response is too large.");
                    buffer.Write(block,0,count);
                }
                return Parse(Encoding.UTF8.GetString(buffer.ToArray()),current,previews);
            }
        }
    }
}
