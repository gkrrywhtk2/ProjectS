using UnityEngine;
namespace GameShell
{
    public class CollectorTest : MonoBehaviour
    {
        [SerializeField] private GSUICollectorCaller _collectorCanvas;
        [SerializeField] private GSUICollectorCaller _collectorWorld;
        [SerializeField] private GSUICollectorCaller _collectorWorldCanvas;

        [SerializeField] private Transform _source;
        [SerializeField] private Transform _sourceWorld;
        [SerializeField] private Transform _sourceWorldCanvas;

        public void OnCollectButtonClick() => _collectorCanvas.Collect(_source, 1);

        public void OnCollectWorldButtonClick() => Collect(_collectorWorld, _sourceWorld, 30, 5, 0.1f, 1f, true);

        public void OnCollectWorldCanvasButtonClick() => _collectorWorldCanvas.Collect(_sourceWorldCanvas,
            () => Debug.Log("Collect Complete"),
            () => Debug.Log("Collect ALL Complete"));

        private void Collect(GSUICollectorCaller collector, Transform source, int totalAmount, int interval = 0,
            float intervalTime = 0, float movementDuration = 1f, bool isFollow = false)
        {
            collector.Collect(source, null, totalAmount, interval, intervalTime, movementDuration, isFollow,
                () => Debug.Log("Collect Complete"),
                () => Debug.Log("Collect ALL Complete"));
        }
    }
}