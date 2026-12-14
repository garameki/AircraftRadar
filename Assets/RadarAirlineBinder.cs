using UnityEngine;

public class RadarAirlineBinder : MonoBehaviour
{
    public AdsbAPIClient apiClient;
    public AirlinePresenter airlinePresenter;

    void OnEnable()
    {
        if (apiClient != null && airlinePresenter != null)
            apiClient.OnActiveAirlineCodesChanged += airlinePresenter.OnActiveAirlinesUpdated;
    }

    void OnDisable()
    {
        if (apiClient != null && airlinePresenter != null)
            apiClient.OnActiveAirlineCodesChanged -= airlinePresenter.OnActiveAirlinesUpdated;
    }
}
