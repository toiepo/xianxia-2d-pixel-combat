using CoreSimulation.Data.Models;
using CoreSimulation.Math;
using Godot;

namespace GameClient;

/// <summary>
/// Tracks horizontal midpoint of both fighters clamped to arena bounds (480x270 = 30 units wide),
/// with smooth Camera Shake and Camera Zoom support.
/// </summary>
public partial class ArenaCameraController : Camera2D
{
	public const float PixelsPerUnit = 16f;
	public const float HalfViewportUnits = 15f;
	public const float EdgePaddingUnits = 2.0f; // 32px half-width so full 64x64 sprite & wall pillar stay inside viewport
	public const float CameraYOffsetPx = -96f;

	private float _shakeIntensity;
	private float _shakeTimer;
	private float _shakeDuration;
	private float _targetZoom = 1.0f;
	private readonly RandomNumberGenerator _rng = new();

	public void AddShake(float intensity, float duration)
	{
		if (intensity >= _shakeIntensity || _shakeTimer <= 0f)
		{
			_shakeIntensity = intensity;
			_shakeDuration = System.Math.Max(0.01f, duration);
			_shakeTimer = _shakeDuration;
		}
	}

	public void SetTargetZoom(float zoom) => _targetZoom = Mathf.Clamp(zoom, 0.85f, 1.6f);

	public void ResetEffects()
	{
		_shakeIntensity = 0f;
		_shakeTimer = 0f;
		_targetZoom = 1.0f;
		Zoom = Vector2.One;
		Offset = Vector2.Zero;
	}

	public void UpdateCamera(FixedVec2 p1Pos, FixedVec2 p2Pos, ArenaBounds bounds, float delta, FixedVec2? superFreezeFocus = null)
	{
		float targetX = superFreezeFocus.HasValue
			? superFreezeFocus.Value.X.ToFloat()
			: (p1Pos.X.ToFloat() + p2Pos.X.ToFloat()) * 0.5f;

		float pad = superFreezeFocus.HasValue ? EdgePaddingUnits + 4.0f : EdgePaddingUnits;
		float minCamX = bounds.LeftX.ToFloat() - pad + HalfViewportUnits;
		float maxCamX = bounds.RightX.ToFloat() + pad - HalfViewportUnits;

		float clampedX = minCamX <= maxCamX
			? Mathf.Clamp(targetX, minCamX, maxCamX)
			: (bounds.LeftX.ToFloat() + bounds.RightX.ToFloat()) * 0.5f;

		Position = new Vector2(Mathf.Round(clampedX * PixelsPerUnit), CameraYOffsetPx);

		float z = Mathf.Lerp(Zoom.X, _targetZoom, Mathf.Clamp(delta * 12f, 0f, 1f));
		Zoom = new Vector2(z, z);

		if (_shakeTimer > 0f)
		{
			_shakeTimer = System.Math.Max(0f, _shakeTimer - delta);
			float factor = _shakeTimer / _shakeDuration;
			Offset = new Vector2(
				_rng.RandfRange(-_shakeIntensity, _shakeIntensity) * factor,
				_rng.RandfRange(-_shakeIntensity, _shakeIntensity) * factor);
		}
		else
		{
			Offset = Vector2.Zero;
		}
	}
}
