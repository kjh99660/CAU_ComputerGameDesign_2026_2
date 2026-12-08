using UnityEngine;

[DefaultExecutionOrder(110)]   // 칼집 스크립트(100)보다 뒤에 실행
public class SwordFollowBlend : MonoBehaviour
{
    [Header("보라돌이 참조")]
    public Transform refWeapon;
    public Transform refRightHand;

    [Header("내 캐릭터")]
    public Transform myRightHand;
    public Transform mySheath;          // 내 칼집 오브젝트(FollowReferenceProp이 움직이는 것)

    [Header("칼집 안에 있을 때의 칼 위치 (mySheath 기준, 한 번만 맞춤)")]
    public Vector3 sheathLocalPos;
    public Vector3 sheathLocalEuler;

    [Header("전환")]
    [Range(0f, 1f)] public float handWeight = 0f;  // 0=칼집 기준, 1=손 기준
    public float blendSpeed = 1000f;
    public bool drawn;                              // 발도 상태 (이벤트로 변경)

    public void SetDrawn(bool value) { if (value) Draw(); else Sheathe(); }   // Animation Event용
    public void Draw() { drawn = true; sheathePending = false; }

    // Attack1은 Draw 후 약 0.095초 만에 Sheathe가 오는데 손까지 가는 블렌드는 1/blendSpeed(0.083초)가 걸린다.
    // 프레임이 낮으면 칼이 손에 닿기 전에(같은 프레임이면 뽑히기도 전에) 넣기가 시작되어, 칼이 안 보이거나
    // 칼집↔손 중간 각도로 뒤집힌 채 들어간다. 아직 손에 닿지 않았다면 한 프레임은 손에 쥔 모습을 보여 준 뒤 넣는다.
    public void Sheathe()
    {
        if (drawn && handWeight < 1f) sheathePending = true;
        else drawn = false;
    }

    // 라운드 초기화용: 블렌드 없이 즉시 칼집에 넣은 상태로 만든다.
    public void ResetSheathed()
    {
        drawn = false;
        sheathePending = false;
        handWeight = 0f;
    }

    public float sizeRatio = 1f;
    private bool simulationActive = true;
    private bool sheathePending;

    public void SetSimulationActive(bool value) { simulationActive = value; }

    // 한 프레임만큼 블렌드를 진행한다. (LateUpdate가 호출, 테스트에서도 직접 호출)
    public void Step(float deltaTime)
    {
        if (sheathePending)
        {
            sheathePending = false;
            drawn = false;
            handWeight = 1f;
            return;
        }
        handWeight = Mathf.MoveTowards(handWeight, drawn ? 1f : 0f, blendSpeed * deltaTime);
    }

    void LateUpdate()
    {
        if (simulationActive)
            Step(Time.deltaTime);

        // 1) 손 기준 (기존 방식)
        Vector3 handPos = myRightHand.position + (refWeapon.position - refRightHand.position) * sizeRatio;
        Quaternion handRot = refWeapon.rotation;

        // 2) 칼집 기준
        Vector3 sheathPos = mySheath.TransformPoint(sheathLocalPos);
        Quaternion sheathRot = mySheath.rotation * Quaternion.Euler(sheathLocalEuler);

        transform.position = Vector3.Lerp(sheathPos, handPos, handWeight);
        transform.rotation = Quaternion.Slerp(sheathRot, handRot, handWeight);
    }
}
