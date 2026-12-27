using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace AssetUsageDetectorNamespace
{
	public class SearchResultTooltip : EditorWindow
	{
		private static SearchResultTooltip mainWindow;
		private static string tooltip;

        private static readonly MethodInfo showEditorWindowAsTooltipMethod = typeof(EditorWindow).GetMethod("ShowTooltip", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

		private static GUIStyle m_style;
		internal static GUIStyle Style
		{
			get
			{
				if( m_style == null )
				{
					m_style = (GUIStyle) typeof( EditorStyles ).GetProperty( "tooltip", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static ).GetValue( null, null );
					m_style.richText = true;
				}

				return m_style;
			}
		}

		public static void Show( Rect sourcePosition, string tooltip )
		{
            // Don't lose focus to the previous window
            EditorWindow prevFocusedWindow = focusedWindow;

            if (!mainWindow)
            {
                mainWindow = CreateInstance<SearchResultTooltip>();

                if (showEditorWindowAsTooltipMethod != null)
                    showEditorWindowAsTooltipMethod.Invoke(mainWindow, null);
                else
                    mainWindow.ShowPopup();
            }

			Vector2 preferredSize = Style.CalcSize( new GUIContent( tooltip ) ) + Style.contentOffset + new Vector2( Style.padding.horizontal + Style.margin.horizontal, Style.padding.vertical + Style.margin.vertical );
			Rect preferredPosition;

			Rect positionLeft = new Rect( sourcePosition.position - new Vector2( preferredSize.x, 0f ), preferredSize );
            Rect screenFittedPositionLeft = Utilities.GetScreenFittedRect(positionLeft, mainWindow);

			Vector2 positionOffset = positionLeft.position - screenFittedPositionLeft.position;
			Vector2 sizeOffset = positionLeft.size - screenFittedPositionLeft.size;
			if( positionOffset.sqrMagnitude <= 400f && sizeOffset.sqrMagnitude <= 400f )
				preferredPosition = screenFittedPositionLeft;
			else
			{
				Rect positionRight = new Rect( sourcePosition.position + new Vector2( sourcePosition.width, 0f ), preferredSize );
                Rect screenFittedPositionRight = Utilities.GetScreenFittedRect(positionRight, mainWindow);

				Vector2 positionOffset2 = positionRight.position - screenFittedPositionRight.position;
				Vector2 sizeOffset2 = positionRight.size - screenFittedPositionRight.size;
				if( positionOffset2.magnitude + sizeOffset2.magnitude < positionOffset.magnitude + sizeOffset.magnitude )
					preferredPosition = screenFittedPositionRight;
				else
					preferredPosition = screenFittedPositionLeft;
			}

            /// If the tooltip overflows into <see cref="AssetUsageDetectorWindow"/>, try showing it below/above the hovered row.
            Rect sourceRect = new Rect(sourcePosition.x + 10f, sourcePosition.y - 4f, sourcePosition.width - 20f, EditorGUIUtility.singleLineHeight + AssetUsageDetectorSettings.ExtraRowHeight + 8f);
            if (preferredPosition.Overlaps(sourceRect))
            {
                Rect positionBelow = new Rect(preferredPosition.x,sourceRect.yMax,preferredPosition.width,preferredPosition.height);
                if (!positionBelow.Overlaps(sourceRect))
                    preferredPosition = positionBelow;
                else
                {
                    Rect positionAbove = new Rect(preferredPosition.x,sourceRect.yMin - preferredPosition.height,preferredPosition.width,preferredPosition.height);
                    if (!positionAbove.Overlaps(sourceRect))
                        preferredPosition = positionAbove;
                }
            }

			SearchResultTooltip.tooltip = tooltip;
			mainWindow.minSize = preferredPosition.size;
			mainWindow.position = preferredPosition;
			mainWindow.Repaint();

            if (prevFocusedWindow != null && showEditorWindowAsTooltipMethod == null)
                prevFocusedWindow.Focus();
		}

		public static void Hide()
		{
			if( mainWindow )
			{
				mainWindow.Close();
				mainWindow = null;
			}
		}

        protected void OnEnable()
        {
            wantsMouseEnterLeaveWindow = true;
        }

        private void OnGUI()
		{
            if (Event.current.type == EventType.MouseLeaveWindow || Event.current.type == EventType.MouseDown)
            {
                Hide();
                GUIUtility.ExitGUI();
            }

			GUI.Label( new Rect( Vector2.zero, position.size ), tooltip, Style );
		}
	}
}