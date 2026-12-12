// =====================================================================
//  BunoTunner  -  controle de ventoinhas / OC / sensores (visual Windows XP)
//  Compila com o csc.exe que ja vem no Windows (C# 5, .NET Framework 4.x): veja build.bat
//  Ajudantes de internet e WMI usados por varias partes do programa
// =====================================================================
using System;
using System.Collections.Generic;
using System.Management;
using System.Net;

namespace BunoTunner
{
    // v1.59: um lugar so para os pedidos simples de internet (TLS 1.2, identificacao do programa e tempo limite)
    // e para fechar a resposta que chega junto com um erro (404, 403...): aberta, ela segura uma das poucas conexoes por site
    static class Net
    {
        public const string UA = "BunoTunner";
        public static void Tls() { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch (Exception) { } }
        public static HttpWebRequest Req(string url, int timeoutMs)
        {
            Tls();
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = UA; rq.Timeout = timeoutMs;
            return rq;
        }
        public static void Close(Exception ex)
        {
            WebException we = ex as WebException;
            try { if (we != null && we.Response != null) we.Response.Close(); } catch (Exception) { }
        }
    }

    // v1.59: percorre o resultado de uma consulta WMI e libera a lista e cada item no fim (mesmo saindo do laco no meio)
    static class Wmi
    {
        public static IEnumerable<ManagementBaseObject> Each(ManagementObjectSearcher s)
        {
            using (ManagementObjectCollection c = s.Get())
                foreach (ManagementBaseObject o in c)
                    using (o) yield return o;
        }
    }
}
