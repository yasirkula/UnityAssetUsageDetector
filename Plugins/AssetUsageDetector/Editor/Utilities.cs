using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Jobs;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
#if ASSET_USAGE_URP
using UnityEngine.Rendering.Universal;
#endif
#if ASSET_USAGE_ADDRESSABLES
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;
#endif
using UnityEngine.SceneManagement;
using UnityEngine.U2D;
using Object = UnityEngine.Object;

namespace AssetUsageDetectorNamespace
{
	public static class Utilities
	{
        // A set of commonly used types that won't be searched for references
        private static readonly HashSet<Type> commonUnsearchableTypes = new HashSet<Type>()
        {
            typeof(string), typeof(Vector4), typeof(Vector3), typeof(Vector2), typeof(Rect),
            typeof(Vector3Int), typeof(Vector2Int), typeof(RectInt), typeof(BoundsInt),
            typeof(Quaternion), typeof(Color), typeof(Color32), typeof(LayerMask), typeof(Bounds),
            typeof(Matrix4x4), typeof(AnimationCurve), typeof(Gradient), typeof(RectOffset),
#if UNITY_6000_3_OR_NEWER
            typeof(TransformHandle),
#endif
#if ASSET_USAGE_ADDRESSABLES
            typeof(ProvideHandle),
#endif
#if ASSET_USAGE_URP
            typeof(UniversalRenderer).Assembly.GetType("UnityEngine.Rendering.Universal.DebugHandler"), // It takes an absurdly long time to search this
#endif
		};
        private static readonly Dictionary<Type, bool> typeSearchableStateLookup = new();

		private static readonly string reflectionNamespace = typeof( Assembly ).Namespace;
		private static readonly string nativeCollectionsNamespace = typeof( NativeArray<int> ).Namespace;

        private static MethodInfo screenFittedRectGetter;
        private static FieldInfo editorWindowHostViewGetter;
        private static PropertyInfo hostViewContainerWindowGetter;

		private static readonly Func<Object, bool, bool> prefabHasAnyOverridesGetter = (Func<Object, bool, bool>) Delegate.CreateDelegate( typeof( Func<Object, bool, bool> ), typeof( PrefabUtility ).GetMethod( "HasObjectOverride", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static ) );

		private static readonly HashSet<string> folderContentsSet = new HashSet<string>();

		internal static readonly StringBuilder stringBuilder = new StringBuilder( 400 );

		public static readonly GUILayoutOption GL_EXPAND_WIDTH = GUILayout.ExpandWidth( true );
		public static readonly GUILayoutOption GL_EXPAND_HEIGHT = GUILayout.ExpandHeight( true );
		public static readonly GUILayoutOption GL_WIDTH_25 = GUILayout.Width( 25 );
		public static readonly GUILayoutOption GL_WIDTH_100 = GUILayout.Width( 100 );
		public static readonly GUILayoutOption GL_WIDTH_250 = GUILayout.Width( 250 );
		public static readonly GUILayoutOption GL_HEIGHT_0 = GUILayout.Height( 0 );
		public static readonly GUILayoutOption GL_HEIGHT_2 = GUILayout.Height( 2 );
		public static readonly GUILayoutOption GL_HEIGHT_30 = GUILayout.Height( 30 );
		public static readonly GUILayoutOption GL_HEIGHT_35 = GUILayout.Height( 35 );
		public static readonly GUILayoutOption GL_HEIGHT_40 = GUILayout.Height( 40 );

		private static GUIStyle m_boxGUIStyle; // GUIStyle used to draw the results of the search
		public static GUIStyle BoxGUIStyle
		{
			get
			{
				if( m_boxGUIStyle == null )
				{
					m_boxGUIStyle = new GUIStyle( EditorStyles.helpBox )
					{
						alignment = TextAnchor.MiddleCenter,
						font = EditorStyles.label.font,
						richText = true
					};

					Color textColor = GUI.skin.button.normal.textColor;
					m_boxGUIStyle.normal.textColor = textColor;
					m_boxGUIStyle.hover.textColor = textColor;
					m_boxGUIStyle.focused.textColor = textColor;
					m_boxGUIStyle.active.textColor = textColor;
					m_boxGUIStyle.fontSize = ( m_boxGUIStyle.fontSize + GUI.skin.button.fontSize ) / 2;
				}

				return m_boxGUIStyle;
			}
		}

		// Check if object is an asset or a Scene object
		public static bool IsAsset( this object obj )
		{
			return obj is Object && AssetDatabase.Contains( (Object) obj );
		}

		public static bool IsAsset( this Object obj )
		{
			return AssetDatabase.Contains( obj );
		}

		// Check if object is a folder asset
		public static bool IsFolder( this Object obj )
		{
			return obj is DefaultAsset && AssetDatabase.IsValidFolder( AssetDatabase.GetAssetPath( obj ) );
		}

		public static T GetPrefabParent<T>( this T obj ) where T : Object
		{
			return PrefabUtility.GetCorrespondingObjectFromSource( obj );
		}

		public static bool HasAnyPrefabOverrides( this Object obj )
		{
			if( obj.GetPrefabParent() == null )
				return false;

			return prefabHasAnyOverridesGetter( obj, false );
		}

		public static bool HasAnyPrefabOverrides( this GameObject gameObject )
		{
			if( gameObject.GetPrefabParent() == null )
				return false;

			if( !PrefabUtility.HasPrefabInstanceAnyOverrides( gameObject, false ) )
				return false;

			Transform rootTransform = gameObject.transform;
			List<Component> components = new List<Component>( 8 );
			Stack<Transform> stack = new Stack<Transform>( 8 );
			stack.Push( rootTransform );

			while( stack.Count > 0 )
			{
				Transform transform = stack.Pop();
				Transform prefab = transform.GetPrefabParent();
				if( prefab == null ) // GameObject is added as override
					return true;

				if( transform.childCount != prefab.childCount ) // Has some added/destroyed children as override
					return true;

				bool isRootTransform = ReferenceEquals( transform, rootTransform );
				if( !isRootTransform && ( transform.gameObject as Object ).HasAnyPrefabOverrides() ) // GameObject's properties are modified (e.g. name or tag) (excluding root GameObject)
					return true;

				components.Clear();
				transform.GetComponents( components );
				foreach( Component component in components )
				{
					if( component == null )
						continue;

					if( component.GetPrefabParent() == null ) // Component is added as override
						return true;

					if( ( !isRootTransform || !( component is Transform ) ) && component.HasAnyPrefabOverrides() ) // Component is modified (excluding root Transform)
						return true;
				}

				int componentCount = components.Count;
				components.Clear();
				prefab.GetComponents( components );
				if( components.Count != componentCount ) // Has some destroyed components as override
					return true;

				for( int i = 0, childCount = transform.childCount; i < childCount; i++ )
				{
					Transform child = transform.GetChild( i );
					if( child != null )
						stack.Push( child );
				}
			}

			return false;
		}

#if UNITY_6000_3_OR_NEWER
        public static EntityId GetEntityId(this Object obj)
        {
            return obj.GetEntityId();
        }

        public static Object EntityIdToObject(EntityId entityId)
        {
            return EditorUtility.EntityIdToObject(entityId);
        }
#else
        public static int GetEntityId(this Object obj)
        {
            return obj.GetInstanceID();
        }
        
        public static Object EntityIdToObject(int instanceID)
        {
            return EditorUtility.InstanceIDToObject(instanceID);
        }
#endif

		// Returns an enumerator to iterate through all asset paths in the folder
		public static IEnumerable<string> EnumerateFolderContents( Object folderAsset )
		{
			string[] folderContents = AssetDatabase.FindAssets( "", new string[] { AssetDatabase.GetAssetPath( folderAsset ) } );
			if( folderContents == null )
				return new EmptyEnumerator<string>();

			folderContentsSet.Clear();
			for( int i = 0; i < folderContents.Length; i++ )
			{
				string filePath = AssetDatabase.GUIDToAssetPath( folderContents[i] );
				if( !string.IsNullOrEmpty( filePath ) && !AssetDatabase.IsValidFolder( filePath ) )
					folderContentsSet.Add( filePath );
			}

			return folderContentsSet;
		}

		public static void GetObjectsToSelectAndPing( this Object obj, out Object selection, out Object pingTarget )
		{
			if( obj == null || obj.Equals( null ) )
			{
				selection = pingTarget = null;
				return;
			}

			if( obj is Component )
				obj = ( (Component) obj ).gameObject;

			selection = pingTarget = obj;

			if( obj.IsAsset() )
			{
				if( obj is GameObject )
				{
					// Pinging a prefab only works if the pinged object is the root of the prefab or a direct child of it. Pinging any grandchildren
					// of the prefab doesn't work; in which case, traverse the parent hierarchy until a pingable parent is reached
					Transform objTR = ( (GameObject) obj ).transform.root;

					PrefabAssetType prefabAssetType = PrefabUtility.GetPrefabAssetType( objTR.gameObject );
					if( prefabAssetType == PrefabAssetType.Regular || prefabAssetType == PrefabAssetType.Variant )
					{
						string assetPath = AssetDatabase.GetAssetPath( objTR.gameObject );
						PrefabStage openPrefabStage = PrefabStageUtility.GetCurrentPrefabStage();
						if( openPrefabStage != null && openPrefabStage.stageHandle.IsValid() && assetPath == openPrefabStage.assetPath )
						{
							GameObject prefabStageGO = FollowSymmetricHierarchy( (GameObject) obj, ( (GameObject) obj ).transform.root.gameObject, openPrefabStage.prefabContentsRoot );
							if( prefabStageGO != null )
							{
								objTR = prefabStageGO.transform;
								selection = objTR.gameObject;
							}
						}
						else if( obj != objTR.gameObject )
							selection = objTR.gameObject;
					}
					else if( prefabAssetType == PrefabAssetType.Model )
					{
						objTR = ( (GameObject) obj ).transform;
						while( objTR.parent != null && objTR.parent.parent != null )
							objTR = objTR.parent;
					}

					pingTarget = objTR.gameObject;
				}
				else if( ( obj.hideFlags & ( HideFlags.HideInInspector | HideFlags.HideInHierarchy ) ) != HideFlags.None )
				{
					// Can't ping assets that are hidden from Project window (e.g. animator states of AnimatorController), ping the main asset at that path instead
					pingTarget = AssetDatabase.LoadMainAssetAtPath( AssetDatabase.GetAssetPath( obj ) );
				}
				else if( !AssetDatabase.IsMainAsset( obj ) && Array.IndexOf( AssetDatabase.LoadAllAssetRepresentationsAtPath( AssetDatabase.GetAssetPath( obj ) ), obj ) < 0 )
				{
					// VFX Graph assets' nodes are serialized as part of the graph but they are invisible in the Project window even though their hideFlags is None (I don't know how)
					pingTarget = AssetDatabase.LoadMainAssetAtPath( AssetDatabase.GetAssetPath( obj ) );
				}
			}
		}

		// We are passing "go"s root Transform to thisRoot parameter. If we use go.transform.root instead, when we are in prefab mode on
		// newer Unity versions, it points to the preview scene at the root of the prefab stage instead of pointing to the actual root of "go"
		public static GameObject FollowSymmetricHierarchy( this GameObject go, GameObject thisRoot, GameObject symmetricRoot )
		{
			Transform target = go.transform;
			Transform root1 = thisRoot.transform;
			Transform root2 = symmetricRoot.transform;
			while( root1 != target )
			{
				Transform temp = target;
				while( temp.parent != root1 )
					temp = temp.parent;

				Transform newRoot2;
				int siblingIndex = temp.GetSiblingIndex();
				if( siblingIndex < root2.childCount )
				{
					newRoot2 = root2.GetChild( siblingIndex );
					if( newRoot2.name != temp.name )
						newRoot2 = root2.Find( temp.name );
				}
				else
					newRoot2 = root2.Find( temp.name );

				if( newRoot2 == null )
					return null;

				root2 = newRoot2;
				root1 = temp;
			}

			return root2.gameObject;
		}

		// Returns -1 if t1 is above t2 in Hierarchy, 1 if t1 is below t2 in Hierarchy and 0 if they are the same object
		public static int CompareHierarchySiblingIndices( Transform t1, Transform t2 )
		{
			Transform parent1 = t1.parent;
			Transform parent2 = t2.parent;

			if( parent1 == parent2 )
				return t1.GetSiblingIndex() - t2.GetSiblingIndex();

			int deltaHierarchyDepth = 0;
			for( ; parent1; parent1 = parent1.parent )
				deltaHierarchyDepth++;
			for( ; parent2; parent2 = parent2.parent )
				deltaHierarchyDepth--;

			for( ; deltaHierarchyDepth > 0; deltaHierarchyDepth-- )
			{
				t1 = t1.parent;
				if( t1 == t2 )
					return 1;
			}
			for( ; deltaHierarchyDepth < 0; deltaHierarchyDepth++ )
			{
				t2 = t2.parent;
				if( t1 == t2 )
					return -1;
			}

			while( t1.parent != t2.parent )
			{
				t1 = t1.parent;
				t2 = t2.parent;
			}

			return t1.GetSiblingIndex() - t2.GetSiblingIndex();
		}

        // Check if instances of this type should be searched for references
        public static bool CanSearchInstancesWithReflection(this Type type)
        {
            if (typeSearchableStateLookup.TryGetValue(type, out bool canSearch))
                return canSearch;

            // To avoid StackOverflowException while searching recursive types like "class NodeList : List<NodeList>", fill the lookup table first
            typeSearchableStateLookup[type] = true;
            if (type.CanSearchInstancesWithReflectionInternal())
                return true;
            
            typeSearchableStateLookup[type] = false;
            return false;
        }

        private static bool CanSearchInstancesWithReflectionInternal(this Type type)
        {
            if (type.IsPrimitive || commonUnsearchableTypes.Contains(type) || type.IsEnum)
                return false;

            // Searching NativeArrays for reference can throw InvalidOperationException if the collection is disposed
            string @namespace = type.Namespace ?? "";
            if (@namespace == nativeCollectionsNamespace)
                return false;

            // Searching assembly variables for reference throws InvalidCastException on .NET 4.0 runtime
            if (typeof(Type).IsAssignableFrom(type) || @namespace == reflectionNamespace)
                return false;

            // Searching Tasks for reference may freeze Unity since Task.Result freezes the active thread if Task hasn't completed yet
            if (typeof(Task).IsAssignableFrom(type))
                return false;

            // Job System and Unity.Mathematics types like float3 can't hold UnityEngine.Object references while taking too much time to search
            if (typeof(IJob).IsAssignableFrom(type) || typeof(IJobFor).IsAssignableFrom(type) || typeof(IJobParallelFor).IsAssignableFrom(type))
                return false;
            if (@namespace.StartsWithFast("Unity.Mathematics"))
                return false;
#if ASSET_USAGE_ADDRESSABLES
            // These take forever to search. I don't know if they can have references to searched objects but excluding them
            // is a tradeoff we must make to ensure the search actually completes
            if (typeof(IResourceLocator).IsAssignableFrom(type))
                return false;
            if (typeof(IResourceProvider).IsAssignableFrom(type))
                return false;
            if (typeof(IResourceLocation).IsAssignableFrom(type))
                return false;
            if (@namespace.StartsWithFast("UnityEngine.AddressableAssets.ResourceLocators"))
                return false;
#endif
#if ASSET_USAGE_URP_17_OR_NEWER
            // Its properties log unnecessary errors to console
            if (typeof(UniversalResourceDataBase).IsAssignableFrom(type))
                return false;
#endif

            // Searching pointers, ref variables or ref structs for reference throws ArgumentException
            if (type.IsPointer || type.IsByRef || type.IsByRefLike)
                return false;

            if (type.IsArray && !type.GetElementType().CanSearchInstancesWithReflection())
                return false;
            if (type.GetGenericArgumentFor(typeof(IList<>)) is Type genericArgument && !genericArgument.CanSearchInstancesWithReflection())
                return false;

            return true;
        }

        public static Type GetGenericArgumentFor(this Type type, Type genericTypeDefinition)
        {
            bool CheckType(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == genericTypeDefinition;

            if (genericTypeDefinition.IsInterface)
            {
                if (CheckType(type))
                    return type.GetGenericArguments()[0];

                foreach (Type @interface in type.GetInterfaces())
                {
                    if (CheckType(@interface))
                        return @interface.GetGenericArguments()[0];
                }
            }
            else
            {
                for (; type != null; type = type.BaseType)
                {
                    if (CheckType(type))
                        return type.GetGenericArguments()[0];
                }
            }

            return null;
        }

		// Get <get> function for a field
		public static VariableGetVal CreateGetter( this FieldInfo fieldInfo, Type type )
		{
			// Commented the IL generator code below because it might actually be slower than simply using reflection
			// Credit: https://www.codeproject.com/Articles/14560/Fast-Dynamic-Property-Field-Accessors
			//DynamicMethod dm = new DynamicMethod( "Get" + fieldInfo.Name, fieldInfo.FieldType, new Type[] { typeof( object ) }, type );
			//ILGenerator il = dm.GetILGenerator();
			//// Load the instance of the object (argument 0) onto the stack
			//il.Emit( OpCodes.Ldarg_0 );
			//// Load the value of the object's field (fi) onto the stack
			//il.Emit( OpCodes.Ldfld, fieldInfo );
			//// return the value on the top of the stack
			//il.Emit( OpCodes.Ret );

			//return (VariableGetVal) dm.CreateDelegate( typeof( VariableGetVal ) );

			return fieldInfo.GetValue;
		}

		// Get <get> function for a property
		public static VariableGetVal CreateGetter( this PropertyInfo propertyInfo )
		{
			// Can't use PropertyWrapper (which uses CreateDelegate) for property getters of structs
			if( propertyInfo.DeclaringType.IsValueType )
			{
				return !propertyInfo.CanRead ? (VariableGetVal) null : ( obj ) =>
				{
					try
					{
						return propertyInfo.GetValue( obj, null );
					}
					catch
					{
						// Property getters may return various kinds of exceptions if their backing fields are not initialized (yet)
						return null;
					}
				};
			}

			Type GenType = typeof( PropertyWrapper<,> ).MakeGenericType( propertyInfo.DeclaringType, propertyInfo.PropertyType );
			return ( (IPropertyAccessor) Activator.CreateInstance( GenType, propertyInfo.GetGetMethod( true ) ) ).GetValue;
		}

		// Check if all open scenes are saved (not dirty)
		public static bool AreScenesSaved()
		{
			for( int i = 0; i < SceneManager.sceneCount; i++ )
			{
				Scene scene = SceneManager.GetSceneAt( i );
				if( scene.isDirty || string.IsNullOrEmpty( scene.path ) )
					return false;
			}

			return true;
		}

		// Returns file extension in lowercase (period not included)
		public static string GetFileExtension( string path )
		{
			int extensionIndex = path.LastIndexOf( '.' );
			if( extensionIndex < 0 || extensionIndex >= path.Length - 1 )
				return "";

			stringBuilder.Length = 0;
			for( extensionIndex++; extensionIndex < path.Length; extensionIndex++ )
			{
				char ch = path[extensionIndex];
				if( ch >= 65 && ch <= 90 ) // A-Z
					ch += (char) 32; // Converted to a-z

				stringBuilder.Append( ch );
			}

			return stringBuilder.ToString();
		}

		// Draw header inside OnGUI
		public static void DrawHeader( string label )
		{
			Color c = GUI.backgroundColor;
			GUI.backgroundColor = AssetUsageDetectorSettings.SettingsHeaderColor;
			GUILayout.Box( label, BoxGUIStyle, GL_EXPAND_WIDTH );
			GUI.backgroundColor = c;
		}

		// Draw horizontal line inside OnGUI
		public static void DrawSeparatorLine()
		{
			GUILayout.Space( 4f );
			GUILayout.Box( "", GL_HEIGHT_2, GL_EXPAND_WIDTH );
			GUILayout.Space( 4f );
		}

        /// <summary>
        /// Restricts the given Rect within the screen's bounds.
        /// </summary>
        public static Rect GetScreenFittedRect(Rect originalRect, EditorWindow editorWindow)
        {
            screenFittedRectGetter ??= typeof(EditorWindow).Assembly.GetType("UnityEditor.ContainerWindow").GetMethod("FitRectToScreen", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

            if (screenFittedRectGetter.GetParameters().Length == 3)
                return (Rect)screenFittedRectGetter.Invoke(null, new object[] { originalRect, true, true });
            else
            {
                // New version introduced in Unity 2022.3.62f1, Unity 6.0.49f1 and Unity 6.1.0f1.
                // Usage example: https://github.com/Unity-Technologies/UnityCsReference/blob/10f8718268a7e34844ba7d59792117c28d75a99b/Editor/Mono/EditorWindow.cs#L1264
                editorWindowHostViewGetter ??= typeof(EditorWindow).GetField("m_Parent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                hostViewContainerWindowGetter ??= typeof(EditorWindow).Assembly.GetType("UnityEditor.HostView").GetProperty("window", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

                return (Rect)screenFittedRectGetter.Invoke(null, new object[] { originalRect, originalRect.center, true, hostViewContainerWindowGetter.GetValue(editorWindowHostViewGetter.GetValue(editorWindow), null) });
            }
        }

		// Check if all the objects inside the list are null
		public static bool IsEmpty( this List<ObjectToSearch> objectsToSearch )
		{
			if( objectsToSearch == null )
				return true;

			for( int i = 0; i < objectsToSearch.Count; i++ )
			{
				if( objectsToSearch[i].obj != null )
					return false;
			}

			return true;
		}

		// Check if all the objects inside the list are null
		public static bool IsEmpty<T>( this List<T> objects ) where T : Object
		{
			if( objects == null )
				return true;

			for( int i = 0; i < objects.Count; i++ )
			{
				if( objects[i] != null )
					return false;
			}

			return true;
		}

		// Returns true is str starts with prefix
		public static bool StartsWithFast( this string str, string prefix )
		{
			int aLen = str.Length;
			int bLen = prefix.Length;
			int ap = 0; int bp = 0;
			while( ap < aLen && bp < bLen && str[ap] == prefix[bp] )
			{
				ap++;
				bp++;
			}

			return bp == bLen;
		}

		// Returns true is str ends with postfix
		public static bool EndsWithFast( this string str, string postfix )
		{
			int ap = str.Length - 1;
			int bp = postfix.Length - 1;
			while( ap >= 0 && bp >= 0 && str[ap] == postfix[bp] )
			{
				ap--;
				bp--;
			}

			return bp < 0;
		}

		public static bool ContainsFast<T>( this List<T> list, T element )
		{
			if( !( element is ValueType ) )
			{
				for( int i = list.Count - 1; i >= 0; i-- )
				{
					if( ReferenceEquals( list[i], element ) )
						return true;
				}
			}
			else
			{
				for( int i = list.Count - 1; i >= 0; i-- )
				{
					if( element.Equals( list[i] ) )
						return true;
				}
			}

			return false;
		}
		
		public static List<Sprite> GetPackedSprites(this SpriteAtlas spriteAtlas)
		{
			SpriteAtlas masterAtlas = spriteAtlas.isVariant ? spriteAtlas.GetMasterAtlas() : null;
			Object[] packables = (masterAtlas != null) ? masterAtlas.GetPackables() : spriteAtlas.GetPackables();
			List<Sprite> result = new(packables.Length);

			foreach (Object packable in packables)
			{
				if (packable == null)
					continue;
            
				if (packable.IsFolder())
				{
					foreach (string guid in AssetDatabase.FindAssets("t:Sprite", new[] { AssetDatabase.GetAssetPath(packable) }))
					{
						foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
						{
							if (asset is Sprite sprite)
								result.Add(sprite);
						}
					}
				}
				else if (packable is Texture2D)
				{
					foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(packable)))
					{
						if (asset is Sprite sprite)
							result.Add(sprite);
					}
				}
				else if (packable is Sprite sprite)
					result.Add(sprite);
			}
			
			return result;
		}
	}
}
