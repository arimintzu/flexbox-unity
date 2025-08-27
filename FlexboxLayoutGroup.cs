using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace EdgefolkStudio.UI
{
    public class FlexboxLayoutGroup : LayoutGroup
    {
        #region Types
        private enum HeightMode { Fixed, MatchWidth, AspectRatio }
        private enum JustifyMode { Start, Center, End, SpaceBetween, SpaceAround, SpaceEvenly }
        private enum AlignItemsMode { Start, Center, End, Stretch }
        #endregion

        #region Inspector
        [Header("Wrapping")]
        [SerializeField] private int _maxPerRow = 3;

        [Header("Gaps")]
        [FormerlySerializedAs("_spacingX")]
        [SerializeField] private float _columnGap = 8f;

        [FormerlySerializedAs("_spacingY")]
        [SerializeField] private float _rowGap = 8f;

        [Header("Slot Width Policy")]
        [Tooltip("When ON, every row uses slot width computed for MaxPerRow. Short rows will not stretch.")]
        [SerializeField] private bool _lockSlotWidthToMaxPerRow = true;

        [Header("Sizing")]
        [SerializeField] private HeightMode _heightMode = HeightMode.MatchWidth;
        [SerializeField] private float _fixedHeight = 100f;
        [SerializeField] private float _aspect = 1f; // height = width * aspect

        [Header("Flexbox-like")]
        [SerializeField] private JustifyMode _justifyContent = JustifyMode.Start;
        [SerializeField] private AlignItemsMode _alignItems = AlignItemsMode.Stretch;

        [Header("Control Child Size (LayoutElement/Preferred)")]
        [SerializeField] private bool _controlChildWidth = true;
        [SerializeField] private bool _controlChildHeight = true;
        [Tooltip("If false, child preferred sizes may exceed the slot (overflow).")]
        [SerializeField] private bool _clampChildToSlot = true;

        [Header("Misc")]
        [SerializeField] private bool _snapToPixels = true;
        #endregion

        #region Properties
        public int MaxPerRow => Mathf.Max(1, _maxPerRow);
        public float ColumnGap => Mathf.Max(0f, _columnGap);
        public float RowGap => Mathf.Max(0f, _rowGap);
        public bool LockSlotWidthToMaxPerRow => _lockSlotWidthToMaxPerRow;
        public float FixedHeight => Mathf.Max(0f, _fixedHeight);
        public float Aspect => Mathf.Max(0f, _aspect);
        #endregion

        #region Events
        public event Action<Vector2> OnLayoutRebuilt;
        #endregion

        #region Runtime Data
        private Vector2 _requiredSize = Vector2.zero;
        #endregion

        #region Unity Lifecycle
        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            _requiredSize = CalculateLayout(requiredOnly: true);
            SetLayoutInputForAxis(_requiredSize.x, _requiredSize.x, -1, 0);
        }

        public override void CalculateLayoutInputVertical()
        {
            _requiredSize = CalculateLayout(requiredOnly: true);
            SetLayoutInputForAxis(_requiredSize.y, _requiredSize.y, -1, 1);
        }

        public override void SetLayoutHorizontal()
        {
            CalculateLayout(requiredOnly: false);
        }

        public override void SetLayoutVertical()
        {
            OnLayoutRebuilt?.Invoke(_requiredSize);
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            SetDirty();
        }

        protected override void OnTransformChildrenChanged()
        {
            base.OnTransformChildrenChanged();
            SetDirty();
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            _maxPerRow = Mathf.Max(1, _maxPerRow);
            _columnGap = Mathf.Max(0f, _columnGap);
            _rowGap = Mathf.Max(0f, _rowGap);
            _fixedHeight = Mathf.Max(0f, _fixedHeight);
            _aspect = Mathf.Max(0f, _aspect);
            SetDirty();
        }
#endif
        #endregion

        #region Layout Core
        private struct RowInfo
        {
            public int IndexStart;
            public int Count;
            public float SlotW;
            public float RowH;
            public float InnerWidth; // width actually occupied by items + gaps between them
        }

        private Vector2 CalculateLayout(bool requiredOnly)
        {
            var children = rectChildren;
            int childCount = children.Count;

            float outerWidth = rectTransform.rect.width;
            float innerWidth = Mathf.Max(0f, outerWidth - padding.horizontal);

            float SlotWidthForColumns(int cols)
            {
                cols = Mathf.Max(1, cols);
                float totalGaps = ColumnGap * (cols - 1);
                return Mathf.Max(0f, (innerWidth - totalGaps) / cols);
            }

            float ResolveRowHeight(float slotW)
            {
                switch (_heightMode)
                {
                    case HeightMode.Fixed: return FixedHeight;
                    case HeightMode.MatchWidth: return slotW;
                    case HeightMode.AspectRatio: return slotW * Aspect;
                    default: return slotW;
                }
            }

            // 1) Measure rows
            int maxPerRow = MaxPerRow;
            float slotWForMax = SlotWidthForColumns(maxPerRow);

            float totalRowsHeight = 0f;
            float requiredWidth = padding.horizontal;
            List<RowInfo> rows = new List<RowInfo>(Mathf.CeilToInt(childCount / (float)maxPerRow));

            {
                int idx = 0;
                while (idx < childCount)
                {
                    int remaining = childCount - idx;
                    int countThisRow = Mathf.Min(maxPerRow, remaining);

                    // Key change: choose slot width
                    float slotW = LockSlotWidthToMaxPerRow
                        ? slotWForMax
                        : SlotWidthForColumns(countThisRow);

                    float rowH = ResolveRowHeight(slotW);

                    // If not controlling height and not stretching, ensure row fits preferred child heights
                    if (!_controlChildHeight && _alignItems != AlignItemsMode.Stretch)
                    {
                        float maxChildH = 0f;
                        for (int c = 0; c < countThisRow; c++)
                        {
                            var ch = children[idx + c];
                            float pref = LayoutUtility.GetPreferredHeight(ch);
                            float min = LayoutUtility.GetMinHeight(ch);
                            maxChildH = Mathf.Max(maxChildH, Mathf.Max(pref, min));
                        }
                        rowH = Mathf.Max(rowH, maxChildH);
                    }

                    float innerUsed = slotW * countThisRow + ColumnGap * (countThisRow - 1);

                    rows.Add(new RowInfo
                    {
                        IndexStart = idx,
                        Count = countThisRow,
                        SlotW = slotW,
                        RowH = rowH,
                        InnerWidth = innerUsed
                    });

                    requiredWidth = Mathf.Max(requiredWidth, padding.horizontal + innerUsed);
                    totalRowsHeight += rowH;

                    idx += countThisRow;
                    if (idx < childCount) totalRowsHeight += RowGap;
                }
            }

            _requiredSize = new Vector2(requiredWidth, padding.vertical + totalRowsHeight);
            if (requiredOnly) return _requiredSize;

            // 2) Place rows & children
            float y = GetStartOffset(1, totalRowsHeight);

            for (int r = 0; r < rows.Count; r++)
            {
                var row = rows[r];

                float free = Mathf.Max(0f, innerWidth - row.InnerWidth);
                float spacing = ColumnGap;
                float rowStartX;

                switch (_justifyContent)
                {
                    case JustifyMode.Start:
                        rowStartX = padding.left;
                        break;
                    case JustifyMode.Center:
                        rowStartX = padding.left + free * 0.5f;
                        break;
                    case JustifyMode.End:
                        rowStartX = padding.left + free;
                        break;
                    case JustifyMode.SpaceBetween:
                        spacing = (row.Count > 1)
                            ? (innerWidth - row.SlotW * row.Count) / (row.Count - 1)
                            : 0f;
                        rowStartX = padding.left;
                        break;
                    case JustifyMode.SpaceAround:
                        {
                            float slots = row.Count * 2;
                            float gap = (innerWidth - row.SlotW * row.Count) / slots;
                            spacing = gap * 2f;
                            rowStartX = padding.left + gap;
                            break;
                        }
                    case JustifyMode.SpaceEvenly:
                        {
                            float slots = row.Count + 1;
                            float gap = (innerWidth - row.SlotW * row.Count) / slots;
                            spacing = gap;
                            rowStartX = padding.left + gap;
                            break;
                        }
                    default:
                        rowStartX = padding.left;
                        break;
                }

                for (int c = 0; c < row.Count; c++)
                {
                    var child = rectChildren[row.IndexStart + c];
                    if (child == null) continue;

                    float finalW = row.SlotW;
                    float finalH = row.RowH;

                    // Width from child if not controlling width
                    if (!_controlChildWidth)
                    {
                        float minW = LayoutUtility.GetMinWidth(child);
                        float prefW = LayoutUtility.GetPreferredWidth(child);
                        float target = Mathf.Max(prefW, minW);
                        finalW = _clampChildToSlot ? Mathf.Min(row.SlotW, target) : target;
                    }

                    // Height from child if not controlling / not stretching
                    bool stretch = (_alignItems == AlignItemsMode.Stretch) || _controlChildHeight;
                    if (!stretch)
                    {
                        float minH = LayoutUtility.GetMinHeight(child);
                        float prefH = LayoutUtility.GetPreferredHeight(child);
                        float target = Mathf.Max(prefH, minH);
                        finalH = _clampChildToSlot ? Mathf.Min(row.RowH, target) : target;
                    }

                    float x = rowStartX + c * (row.SlotW + spacing);
                    float childY = y;

                    if (!stretch)
                    {
                        switch (_alignItems)
                        {
                            case AlignItemsMode.Start: childY = y; break;
                            case AlignItemsMode.Center: childY = y + (row.RowH - finalH) * 0.5f; break;
                            case AlignItemsMode.End: childY = y + (row.RowH - finalH); break;
                        }
                    }

                    if (_snapToPixels)
                    {
                        x = Mathf.Round(x);
                        childY = Mathf.Round(childY);
                        finalW = Mathf.Round(finalW);
                        finalH = Mathf.Round(finalH);
                    }

                    SetChildAlongAxis(child, 0, x, finalW);
                    SetChildAlongAxis(child, 1, childY, finalH);
                }

                y += row.RowH + RowGap;
            }

            return _requiredSize;
        }
        #endregion
    }

}