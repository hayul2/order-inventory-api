namespace OrderInventoryApi.Security;

/// <summary>비밀번호 단방향 해시/검증 추상화</summary>
public interface IPasswordHasher
{
    /// <summary>평문 비밀번호를 솔트가 포함된 해시 문자열로 변환한다.</summary>
    string Hash(string password);

    /// <summary>평문 비밀번호가 저장된 해시와 일치하는지 검증한다(타이밍 공격 방지 비교).</summary>
    bool Verify(string password, string passwordHash);
}
