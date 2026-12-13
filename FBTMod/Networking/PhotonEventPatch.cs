using HarmonyLib;
using Il2CppExitGames.Client.Photon;
using Il2CppPhoton.Realtime;

namespace FBTMod.Networking;

// Sees every Photon event the game receives, without registering a callback with the game's client.
// Only our binding event code is acted on; everything else passes through untouched.

[HarmonyPatch(typeof(LoadBalancingClient), nameof(LoadBalancingClient.OnEvent))]
internal static class PhotonEventPatch
{
    private static void Postfix(EventData photonEvent)
    {
        try
        {
            NetworkingService.Instance?.OnPhotonEvent(photonEvent);
        }
#pragma warning disable CA1031 
        catch (Exception e)
#pragma warning restore CA1031
        {
            Logger.Error("FBT: error handling Photon event: " + e.Message);
        }
    }
}
