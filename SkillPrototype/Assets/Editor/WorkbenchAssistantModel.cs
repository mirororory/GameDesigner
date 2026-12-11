using System;
using System.Net.Http;
using System.Linq;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace BladeLab.Editor
{
    // The provider returns proposed editor operations. It never receives editor callbacks.
    internal static class WorkbenchAssistantModel
    {
        [Serializable] private sealed class Message { public string role, content; }
        [Serializable] private sealed class Request { public string model; public Message[] messages; public bool stream; }
        [Serializable] private sealed class Choice { public Message message; public string finish_reason; }
        [Serializable] private sealed class Reply { public Choice[] choices; }

                private static readonly string[] ResponseFormats =
        {
            @"{""type"":""json_schema"",""json_schema"":{""name"":""workbench_action"",""schema"":{""type"":""object"",""properties"":{""operations"":{""type"":""array"",""items"":{""type"":""object"",""properties"":{""kind"":{""type"":""string"",""enum"":[""recovery"",""windup"",""rotate"",""tip"",""leftFoot"",""effect"",""sound"",""markers"",""progress"",""edge"",""roll""]},""frame"":{""type"":""integer""},""end"":{""type"":""integer""},""percent"":{""type"":""integer""},""index"":{""type"":""integer""},""point"":{""type"":""object"",""properties"":{""x"":{""type"":""number""},""y"":{""type"":""number""},""z"":{""type"":""number""}},""required"":[""x"",""y"",""z""],""additionalProperties"":false},""onHit"":{""type"":""boolean""}},""required"":[""kind""],""additionalProperties"":false}}},""required"":[""operations""],""additionalProperties"":false}}}",
            @"{""type"":""json_schema"",""json_schema"":{""name"":""workbench_search"",""schema"":{""type"":""object"",""properties"":{""keyword"":{""type"":""string""},""type"":{""type"":""integer""}},""required"":[""keyword"",""type""],""additionalProperties"":false}}}",
            @"{""type"":""json_schema"",""json_schema"":{""name"":""workbench_diagnostic"",""schema"":{""type"":""object"",""properties"":{""record"":{""type"":""integer""},""explanation"":{""type"":""string""}},""required"":[""record"",""explanation""],""additionalProperties"":false}}}"
        };

        internal static bool ValidEndpoint(string value, out Uri uri)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri)) return false;
            return string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp);
        }

        internal static async Task<string> Generate(string endpoint, string model, string key, string schema, string prompt, CancellationToken cancel, int outputType = -1)
        {
            if (!ValidEndpoint(endpoint, out var uri) || string.IsNullOrWhiteSpace(model))
                throw new ArgumentException("请填写模型名和完整服务地址。远程服务使用 HTTPS，本机可使用 HTTP。");
            var body = JsonUtility.ToJson(new Request { model = model, messages = new[] {
                new Message { role = "system", content = schema },
                new Message { role = "user", content = prompt } } });
            if (outputType >= 0 && outputType < ResponseFormats.Length)
                body = body.Substring(0,body.Length-1) + ",\"response_format\":" + ResponseFormats[outputType] + "}";
            using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = !uri.IsLoopback }) {
                Timeout = TimeSpan.FromSeconds(90), MaxResponseContentBufferSize = 256 * 1024 };
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            if (!string.IsNullOrWhiteSpace(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancel);
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("模型服务返回 HTTP " + (int)response.StatusCode);
            return Decode(await response.Content.ReadAsStringAsync());
        }

        [Serializable] private sealed class ModelId { public string id; }
        [Serializable] private sealed class ModelList { public ModelId[] data; }

        internal static async Task<string[]> Models(string endpoint,string key,CancellationToken token)
        {
            if (!ValidEndpoint(endpoint,out var uri)) throw new ArgumentException("服务地址无效");
            if (!uri.AbsolutePath.TrimEnd('/').EndsWith("/chat/completions",StringComparison.Ordinal))
                throw new ArgumentException("自动列举模型需要 /chat/completions 地址，也可手动填写模型名");
            string basePath=uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
            var listAddress=new Uri(basePath.Substring(0,basePath.Length-"chat/completions".Length)+"models");
            using var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false,UseProxy=!uri.IsLoopback })
                {Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=256*1024};
            using var request=new HttpRequestMessage(HttpMethod.Get,listAddress);
            if(!string.IsNullOrWhiteSpace(key)) request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key.Trim());
            using var response=await client.SendAsync(request,token);
            response.EnsureSuccessStatusCode();
            var data=JsonUtility.FromJson<ModelList>(await response.Content.ReadAsStringAsync())?.data;
            return (data ?? Array.Empty<ModelId>()).Where(m=>m!=null && !string.IsNullOrWhiteSpace(m.id)).Select(m=>m.id).Distinct().ToArray();
        }

        internal static string Decode(string json)
        {
            var choices = JsonUtility.FromJson<Reply>(json)?.choices;
            string content = choices != null && choices.Length > 0 ? choices[0]?.message?.content?.Trim() : null;
            if (string.IsNullOrEmpty(content)) throw new ArgumentException(choices != null && choices.Length > 0 && choices[0]?.finish_reason == "length" ? "模型耗尽输出长度，请缩短选区或调整服务的推理预算" : "模型未返回有效草稿");
            if (content.StartsWith("```", StringComparison.Ordinal) && content.EndsWith("```", StringComparison.Ordinal))
            {
                int line = content.IndexOf('\n');
                if (line < 0 || content.Length <= line + 4) throw new ArgumentException("草稿格式不完整");
                content = content.Substring(line + 1, content.Length - line - 4).Trim();
            }
            if (!content.StartsWith("{") || !content.EndsWith("}")) throw new ArgumentException("模型返回内容需要是 JSON 对象");
            return content;
        }
    }
}
