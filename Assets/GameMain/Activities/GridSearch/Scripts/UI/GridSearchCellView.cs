using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Lokas.Activities.GridSearch.UI
{
    [RequireComponent(typeof(RectTransform), typeof(Image))]
    public sealed class GridSearchCellView : MonoBehaviour, IPointerClickHandler
    {
        private const float OpenDuration = 0.18f;
        private const float CrackHoldDuration = 0.05f;
        private static readonly Vector2[] ShardOffsets =
        {
            new Vector2(-0.25f, 0.25f), new Vector2(0.23f, 0.25f),
            new Vector2(-0.31f, -0.02f), new Vector2(-0.18f, -0.27f),
            new Vector2(0.24f, -0.24f)
        };

        [SerializeField] private Image m_Image;

        private RectTransform RectTransform => m_Image.rectTransform;
        private Sprite m_ClosedSprite;
        private Sprite m_CrackSprite;
        private Action<int> m_Clicked;
        private Sequence m_OpenTween;
        private bool m_IsOpen;
        private bool m_IsInteractable;

        public int CellId { get; private set; }

        public void Bind(int cellId, Sprite closedSprite, Sprite crackSprite, Action<int> clicked)
        {
            CellId = cellId;
            m_ClosedSprite = closedSprite != null ? closedSprite : m_Image.sprite;
            m_CrackSprite = crackSprite;
            m_Clicked = clicked;
        }

        public void SetClosed(bool interactable)
        {
            KillTween();
            m_IsOpen = false;
            m_IsInteractable = interactable;
            RectTransform.localScale = Vector3.one;
            m_Image.enabled = true;
            m_Image.color = Color.white;
            if (m_ClosedSprite != null) m_Image.sprite = m_ClosedSprite;
            m_Image.raycastTarget = interactable;
        }

        public void SetOpenedImmediate()
        {
            KillTween();
            m_IsOpen = true;
            m_IsInteractable = false;
            RectTransform.localScale = Vector3.one;
            m_Image.raycastTarget = false;
            m_Image.enabled = false;
        }

        public void SetInteractable(bool interactable)
        {
            m_IsInteractable = interactable && !m_IsOpen;
            m_Image.raycastTarget = m_IsInteractable;
        }

        public void PlayDig(Sprite[] shards, Action opened)
        {
            KillTween();
            m_IsOpen = true;
            m_IsInteractable = false;
            m_Image.raycastTarget = false;
            if (m_CrackSprite != null) m_Image.sprite = m_CrackSprite;

            Sequence sequence = DOTween.Sequence();
            m_OpenTween = sequence;
            if (shards != null && shards.Length == ShardOffsets.Length)
            {
                var pieces = new Image[shards.Length];
                sequence.AppendInterval(CrackHoldDuration).AppendCallback(() =>
                {
                    m_Image.enabled = false;
                    foreach (Image piece in pieces) piece.enabled = true;
                });
                for (int index = 0; index < pieces.Length; index++)
                    pieces[index] = AddShard(sequence, shards[index], ShardOffsets[index]);
                sequence.OnKill(() =>
                {
                    foreach (Image piece in pieces)
                    {
                        if (piece == null) continue;
                        piece.enabled = false;
                        if (Application.isPlaying) Destroy(piece.gameObject);
                        else DestroyImmediate(piece.gameObject);
                    }
                    m_OpenTween = null;
                });
            }
            else
            {
                sequence.Append(m_Image.DOFade(0f, OpenDuration).SetEase(Ease.InQuad))
                    .Join(RectTransform.DOPunchScale(Vector3.one * 0.08f, OpenDuration, 5, 0.35f))
                    .OnKill(() => m_OpenTween = null);
            }

            sequence.SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(() =>
                {
                    m_Image.enabled = false;
                    RectTransform.localScale = Vector3.one;
                    opened?.Invoke();
                });
        }

        private Image AddShard(Sequence sequence, Sprite sprite, Vector2 offset)
        {
            var obj = new GameObject("ChocolateShard", typeof(RectTransform), typeof(Image));
            obj.layer = gameObject.layer;
            Transform tray = transform.parent.parent;
            obj.transform.SetParent(tray, false);
            Image piece = obj.GetComponent<Image>();
            piece.sprite = sprite;
            piece.raycastTarget = false;
            piece.preserveAspect = true;
            piece.enabled = false;
            Vector2 cellSize = RectTransform.rect.size;
            RectTransform rect = piece.rectTransform;
            rect.sizeDelta = cellSize * 0.52f;
            rect.position = RectTransform.TransformPoint(RectTransform.rect.center + Vector2.Scale(offset, cellSize));
            Vector2 travel = Vector2.Scale(offset * 1.5f + Vector2.down * 0.22f, cellSize);
            Vector2 end = rect.anchoredPosition + (Vector2)tray.InverseTransformVector(RectTransform.TransformVector(travel));
            sequence.Insert(CrackHoldDuration, rect.DOAnchorPos(end, OpenDuration).SetEase(Ease.OutQuad))
                .Insert(CrackHoldDuration, rect.DOLocalRotate(
                    new Vector3(0f, 0f, Mathf.Sign(offset.x) * 40f), OpenDuration))
                .Insert(CrackHoldDuration, piece.DOFade(0f, OpenDuration).SetEase(Ease.InQuad));
            return piece;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (m_IsInteractable && !m_IsOpen) m_Clicked?.Invoke(CellId);
        }

        private void OnDisable()
        {
            KillTween();
        }

        private void KillTween()
        {
            if (m_OpenTween != null && m_OpenTween.IsActive()) m_OpenTween.Kill();
            m_OpenTween = null;
        }
    }
}
