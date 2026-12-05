using System;
using System.IO;
using System.Security.Cryptography;
namespace Nych.Tissue.Unity
{
    internal static class DataGate
    {
        internal static byte[] Verified(string path,string digest)
        {
            var f=new FileInfo(path);
            if (!f.Exists || f.Length<2 || f.Length>1024*1024) throw new InvalidDataException("Missing or oversized: "+f.Name);
            byte[] bytes=File.ReadAllBytes(path);
            using(var h=SHA256.Create()) if(!string.Equals(BitConverter.ToString(h.ComputeHash(bytes)).Replace("-",""),digest,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Wrong bytes: "+f.Name+". No substitute tools allowed.");
            return bytes;
        }
    }
}
