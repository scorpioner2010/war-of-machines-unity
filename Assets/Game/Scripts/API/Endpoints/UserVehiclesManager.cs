using System;
using System.Text;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace RAV.Scripts.API.Endpoints
{
    public abstract class UserVehiclesManager
    {
        private const float DefaultViewRange = 100f;

        public static async UniTask<(bool ok, string msg, UserVehicleResponse response)> GetMyVehicles(string token)
        {
            string url = HttpLink.APIBase + "/user-vehicles/me";

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET)
            {
                downloadHandler = new DownloadHandlerBuffer(),
            };
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;

            if (req.result == UnityWebRequest.Result.Success)
            {
                var obj = JsonUtility.FromJson<UserVehicleResponseWrapper>("{\"data\":" + resp + "}");
                UserVehicleResponse data = obj != null ? obj.data : null;
                NormalizeUserVehicleResponse(data);
                return (true, resp, data);
            }

            return (false, HttpLink.FormatApiFailure(req), null);
        }

        public static async UniTask<(bool ok, string msg)> SetActive(int vehicleId, string token)
        {
            string url = HttpLink.APIBase + "/user-vehicles/me/active/" + vehicleId;

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPUT)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes("{}")),
                downloadHandler = new DownloadHandlerBuffer(),
            };
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;
            return (req.result == UnityWebRequest.Result.Success, req.result == UnityWebRequest.Result.Success ? resp : HttpLink.FormatApiFailure(req));
        }

        public static async UniTask<(bool ok, string msg)> Remove(int vehicleId, string token)
        {
            string url = HttpLink.APIBase + "/user-vehicles/me/" + vehicleId;

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbDELETE)
            {
                downloadHandler = new DownloadHandlerBuffer(),
            };
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;
            return (req.result == UnityWebRequest.Result.Success, req.result == UnityWebRequest.Result.Success ? resp : HttpLink.FormatApiFailure(req));
        }

        public static async UniTask<(bool ok, string msg)> ConvertFreeXp(int vehicleId, int amount, string token)
        {
            string url = HttpLink.APIBase + "/user-vehicles/" + vehicleId + "/convert-freexp";
            string json = "{\"amount\":" + amount + "}";

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)),
                downloadHandler = new DownloadHandlerBuffer(),
            };
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;
            return (req.result == UnityWebRequest.Result.Success, req.result == UnityWebRequest.Result.Success ? resp : HttpLink.FormatApiFailure(req));
        }

        public static async UniTask<(bool ok, string msg, ResearchVehicleResult data)> Research(int vehicleId, int predecessorVehicleId, string token)
        {
            string url = HttpLink.APIBase + "/user-vehicles/research/" + vehicleId;
            string json = "{\"predecessorVehicleId\":" + predecessorVehicleId + "}";

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)),
                downloadHandler = new DownloadHandlerBuffer(),
            };
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;

            if (req.result == UnityWebRequest.Result.Success)
            {
                var data = JsonUtility.FromJson<ResearchVehicleResult>(resp);
                return (true, resp, data);
            }

            return (false, HttpLink.FormatApiFailure(req), null);
        }

        public static async UniTask<(bool ok, string msg, VehicleXpResponse data)> GetXpInfo(string token)
        {
            string url = HttpLink.APIBase + "/user-vehicles/xp";

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET)
            {
                downloadHandler = new DownloadHandlerBuffer(),
            };
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;

            if (req.result == UnityWebRequest.Result.Success)
            {
                var data = JsonUtility.FromJson<VehicleXpResponse>(resp);
                NormalizeVehicleXpResponse(data);
                return (true, resp, data);
            }

            return (false, HttpLink.FormatApiFailure(req), null);
        }

        public static async UniTask<(bool ok, string msg, BuyVehicleResult data)> Buy(string code, string token)
        {
            string url = HttpLink.APIBase + (code == "nv_l2_bastion"
                ? "/user-vehicles/me/buy-premium/" : "/user-vehicles/me/buy/") + System.Uri.EscapeDataString(code);

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(new byte[0]),
                downloadHandler = new DownloadHandlerBuffer(),
            };
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;

            if (req.result == UnityWebRequest.Result.Success)
            {
                var data = JsonUtility.FromJson<BuyVehicleResult>(resp);
                return (true, resp, data);
            }

            return (false, HttpLink.FormatApiFailure(req), null);
        }

        public static async UniTask<(bool ok, string msg, SellVehicleResult data)> Sell(int vehicleId, string token)
        {
            string url = HttpLink.APIBase + "/user-vehicles/me/sell/" + vehicleId;

            var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes("{}")),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 10,
            };
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", "Bearer " + token);

            try { await req.SendWebRequest(); } catch (UnityWebRequestException) { }

            string resp = req.downloadHandler?.text ?? string.Empty;

            if (req.result == UnityWebRequest.Result.Success)
            {
                var data = JsonUtility.FromJson<SellVehicleResult>(resp);
                return (true, resp, data);
            }

            return (false, HttpLink.FormatApiFailure(req), null);
        }

        private static void NormalizeUserVehicleResponse(UserVehicleResponse response)
        {
            if (response == null || response.vehicles == null)
            {
                return;
            }

            for (int i = 0; i < response.vehicles.Length; i++)
            {
                UserVehicleEntry vehicle = response.vehicles[i];
                if (vehicle != null)
                {
                    vehicle.viewRange = ResolveViewRange(vehicle.viewRange);
                }
            }
        }

        private static void NormalizeVehicleXpResponse(VehicleXpResponse response)
        {
            if (response == null || response.vehicles == null)
            {
                return;
            }

            for (int i = 0; i < response.vehicles.Length; i++)
            {
                VehicleXpItem vehicle = response.vehicles[i];
                if (vehicle != null)
                {
                    vehicle.viewRange = ResolveViewRange(vehicle.viewRange);
                }
            }
        }

        private static float ResolveViewRange(float value)
        {
            if (value > 0f)
            {
                return value;
            }

            return DefaultViewRange;
        }
    }

    [Serializable]
    public class UserVehicleResponse
    {
        public int freeXp;
        public UserVehicleEntry[] vehicles;
    }

    [Serializable]
    public class UserVehicleResponseWrapper
    {
        public UserVehicleResponse data;
    }

    [Serializable]
    public class UserVehicleEntry
    {
        public int id;
        public int vehicleId;
        public string vehicleCode;
        public string vehicleName;
        public int xp;
        public bool isActive;
        public bool isResearched;
        public float viewRange;
        public float enginePower;
    }

    [Serializable]
    public class VehicleXpResponse
    {
        public int freeXp;
        public VehicleXpItem[] vehicles;
    }

    [Serializable]
    public class VehicleXpItem
    {
        public int vehicleId;
        public string vehicleName;
        public int xp;
        public bool isActive;
        public bool isResearched;
        public float viewRange;
        public float enginePower;
    }

    [Serializable]
    public class ResearchVehicleResult
    {
        public bool ok;
        public int vehicleId;
        public int predecessorVehicleId;
        public int spentXp;
        public int remainingPredecessorXp;
        public bool alreadyOwned;
        public bool alreadyResearched;
    }

    [Serializable]
    public class BuyVehicleResult
    {
        public bool ok;
        public int userVehicleId;
        public int vehicleId;
        public int newBolts;
    }

    [Serializable]
    public class SellVehicleResult
    {
        public bool ok;
        public int soldVehicleId;
        public int refundBolts;
        public int newBolts;
    }
}
