using Live2D.Cubism.Core;
using Live2D.Cubism.Framework.Json;
using Live2D.Cubism.Framework.Pose;
using Live2D.Cubism.Framework.Raycasting;
using Live2D.Cubism.Rendering;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public class Live2D_Loader_Hack : MonoBehaviour
{
    public struct ParameterLimit
    {
        public float min;
        public float now;
        public float max;
    }

    public struct MatchCase
    {
        public float value;
        public CubismRenderer cubismRenderer;
    }

    private CubismModel model;

    private Dictionary<string, ParameterLimit> password;
    private Dictionary<string, CubismParameter> passwordParameters;

    [SerializeField]
    public Dictionary<string, MatchCase> matchCase;

    //private CubismDrawable cubismDrawable;
    [SerializeField]
    private TMPro.TMP_Text result;

    //需要修改CubismRenderer 使其的Opacity为公共参数
    void Start()
    {
        password = new Dictionary<string, ParameterLimit>();
        passwordParameters = new Dictionary<string, CubismParameter>();
        matchCase = new Dictionary<string, MatchCase>();

        matchCase.Add("ArtMesh", new MatchCase
        {
            value = 0,
        });
        matchCase.Add("ArtMesh0", new MatchCase
        {
            value = 0,
        });
        matchCase.Add("ArtMesh2", new MatchCase
        {
            value = 1,
        });

        var config = new Live2DModelConfig
        {
            Name = Application.streamingAssetsPath + "/破解这个Live2D模型的密码吧",
            ModelName = "破解用",
            Path = Application.streamingAssetsPath + "/破解这个Live2D模型的密码吧/破解用.model3.json",
        };
        model = GetModelFromPath(config, this.gameObject, false);
        foreach (var item in model.Parameters)
        {
            if (item.name.Contains("Code"))
            {
                password.Add(item.name, new ParameterLimit
                {
                    min = item.MinimumValue,
                    max = item.MaximumValue
                });
                passwordParameters.Add(item.name, item);
                Debug.Log("Adding: " + item.name);
            }
            else
            {
                Debug.Log("Skip: " + item.name);
            }
        }
        foreach (var item in model.Drawables)
        {
            //if (item.name == "ArtMesh0")
            //{
            //    item.gameObject.SetActive(false);
            //}
            if (matchCase.ContainsKey(item.name))
            {
                var mcase = matchCase[item.name];
                mcase.cubismRenderer = item.GetComponent<CubismRenderer>();
                matchCase[item.name] = mcase;
                Debug.Log("Founded: " + item.name);
            }
            else
            {
                Debug.Log("Skip: " + item.name);
            }
        }

    }

    bool started = false;
    public void FixedUpdate()
    {
        if (!started)
        {
            model.ForceUpdateNow();
            started = true;
            StartBruteForce();
        }
    }

    [Tooltip("浮点数精度（小数位数）")]
    public int decimalPlaces = 0; // 默认为2位小数


    // 执行暴力破解
    public void StartBruteForce()
    {
        if (password.Count == 0)
        {
            Debug.LogError("密码字典为空！");
            return;
        }

        // 计算步长 = 10^(-decimalPlaces)
        //float step = Mathf.Pow(0.1f, decimalPlaces);
        float step = 1;
        var keys = password.Keys.ToList();

        // 为每个参数生成可取值列表
        var allValueRanges = new List<List<float>>();
        foreach (var key in keys)
        {
            var param = password[key];
            if (param.max < param.min)
            {
                Debug.LogError($"参数 {key} 的max值不能小于min值");
                return;
            }

            allValueRanges.Add(GenerateValueRange(param.min, param.max, step));
        }

        // 计算总组合数
        long totalCombinations = allValueRanges
            .Select(r => (long)r.Count)
            .Aggregate(1L, (total, count) =>
            {
                long newTotal = total * count;
                if (newTotal < total) // 溢出检测
                {
                    Debug.LogError("组合数过大，已超出long范围");
                    return long.MaxValue;
                }
                return newTotal;
            });

        Debug.Log($"浮点精度: 小数点后{decimalPlaces}位");
        Debug.Log($"总组合数: {totalCombinations.ToString("N0")}");

        // 启动协程执行遍历
        StartCoroutine(ExecuteCombinationsCoroutine(allValueRanges, keys, step, totalCombinations));
    }

    // 协程方式执行遍历（避免卡顿）
    private IEnumerator<object> ExecuteCombinationsCoroutine(
        List<List<float>> allValueRanges,
        List<string> keys,
        float step,
        long totalCombinations)
    {
        // 预计算测试迭代性能
        const long TEST_ITERATIONS = 1000000;
        var testTimer = new System.Diagnostics.Stopwatch();
        testTimer.Start();
        int testCounter = 0;
        int[] testIndices = new int[keys.Count];
        do
        {
            testCounter++;
            if (testCounter >= TEST_ITERATIONS) break;
        } while (!IncrementIndices(testIndices, allValueRanges.Select(r => r.Count).ToArray()));
        testTimer.Stop();

        // 预估每组合耗时间（毫秒）
        double nanoSecPerCombo = (testTimer.Elapsed.TotalMilliseconds * 1000000) / TEST_ITERATIONS;
        double estSeconds = (totalCombinations * nanoSecPerCombo) / 1000000000.0;
        Debug.Log($"预估计算时间: {FormatTime(estSeconds)} (纯生成时间)");

        // 开始正式遍历
        var processTimer = System.Diagnostics.Stopwatch.StartNew();
        int[] currentIndices = new int[keys.Count];
        long processed = 0;
        float lastProgressLogTime = 0;
        const float PROGRESS_LOG_INTERVAL = 2.0f; // 每2秒记录一次进度

        // 当前密码组合
        var currentCombo = new Dictionary<string, float>();

        do
        {
            // 构建当前组合
            for (int i = 0; i < keys.Count; i++)
            {
                currentCombo[keys[i]] = allValueRanges[i][currentIndices[i]];
            }

            // 应用当前密码
            if (ApplyCurrentPassword(currentCombo))
            {
                break;
            }

            // 进度跟踪（根据时间间隔记录）
            processed++;
            if (processTimer.Elapsed.TotalSeconds - lastProgressLogTime > PROGRESS_LOG_INTERVAL)
            {
                lastProgressLogTime = (float)processTimer.Elapsed.TotalSeconds;
                double elapsed = processTimer.Elapsed.TotalSeconds;
                double progress = (double)processed / totalCombinations;
                double remainingSec = (elapsed / progress) * (1 - progress);
                Debug.Log($"进度: {progress:P1} | " +
                          $"已用: {FormatTime(elapsed)} | " +
                          $"剩余: {FormatTime(remainingSec)}");

                // 每2秒交还控制权（避免卡顿）
                yield return null;
            }

        } while (!IncrementIndices(currentIndices, allValueRanges.Select(r => r.Count).ToArray()));

        processTimer.Stop();
        Debug.Log($"计算完成! 总用时: {FormatTime(processTimer.Elapsed.TotalSeconds)}");
    }

    // 生成[min, max]之间指定精度的所有值
    List<float> GenerateValueRange(float min, float max, float step)
    {
        var values = new List<float>();

        // 使用整数循环避免浮点累积误差
        int totalSteps = Mathf.FloorToInt((max - min) / step + 0.0001f) + 1;
        for (int i = 0; i < totalSteps; i++)
        {
            // 精确计算浮点值
            float value = min + i * step;
            // 四舍五入到指定精度
            value = (float)Math.Round(value, decimalPlaces);
            values.Add(value);
        }
        return values;
    }

    // 递增索引数组，返回true表示遍历完成
    bool IncrementIndices(int[] indices, int[] maxCounts)
    {
        for (int i = indices.Length - 1; i >= 0; i--)
        {
            indices[i]++;
            if (indices[i] < maxCounts[i]) return false;
            indices[i] = 0; // 进位
        }
        return true; // 所有索引已重置，遍历完成
    }

    // 格式化时间显示
    string FormatTime(double seconds)
    {
        if (seconds < 60)
            return $"{seconds:F1}秒";
        if (seconds < 3600)
            return $"{seconds / 60:F1}分";
        if (seconds < 86400)
            return $"{seconds / 3600:F1}小时";

        return $"{seconds / 86400:F1}天";
    }

    // 应用当前密码（需自行实现）
    private bool ApplyCurrentPassword(Dictionary<string, float> combination)
    {
        foreach (var item in passwordParameters)
        {
            item.Value.Value = combination[item.Key];
        }
        model.ForceUpdateNow();
        model.ForceUpdateNow();
        bool isOk = true;
        foreach (var item in matchCase)
        {
            if (item.Value.cubismRenderer.Opacity != item.Value.value)
            {
                isOk = false;
            }
        }
        if (isOk)
        {
            Debug.Log("Success!");
            var resultText = "";
            foreach (var itema in combination)
            {
                resultText += itema.Key + ": " + itema.Value + ", ";
                Debug.Log("Name: " + itema.Key + ", Pass: " + itema.Value);
            }
            result.text = resultText;
            return true;
        }
        return false;
    }



    public CubismModel GetModelFromPath(Live2DModelConfig config, GameObject parent, bool isRemote = false)
    {
        try
        {
            string ModelPath = config.Path;

#if UNITY_EDITOR
            Debug.Log(ModelPath);
#endif

            if (System.IO.File.Exists(ModelPath))
            {
                var ModelFullName = ModelPath;
                var model3Json = CubismModel3Json.LoadAtPath(ModelFullName, BuiltinLoadAssetAtPath);
                var motions = model3Json.FileReferences.Motions.Motions;
                var model = model3Json.ToModel(true);

                try
                {
                    var Scale = 7f;
                    model.gameObject.transform.localScale += new Vector3(Scale, Scale);
                    CubismRenderController cubisumRenderController = model.GetComponent<CubismRenderController>();
                    cubisumRenderController.SortingMode = CubismSortingMode.BackToFrontOrder;


                    CubismDrawable[] drawables = model.Drawables;
                    for (int i = 0; i < drawables.Length; i++)
                    {
                        CubismRaycastable cubismRaycastable = drawables[i].gameObject.AddComponent<CubismRaycastable>();
                        cubismRaycastable.Precision = CubismRaycastablePrecision.Triangles;
                        cubismRaycastable.enabled = false;
                    }
                    model.gameObject.AddComponent<CubismRaycaster>();
                    //处理动画(Motion)
                    Animation animation = model.gameObject.AddComponent<Animation>();
                    var animationClips = new ArrayList();
                    var modelD = Path.GetDirectoryName(ModelPath);
                    if (motions != null && motions.Length > 0)
                    {
                        for (var i = 0; i < motions.Length; ++i)
                        {
                            for (var j = 0; j < motions[i].Length; ++j)
                            {
                                string MotionPath = modelD + "/" + motions[i][j].File;
                                CubismMotion3Json cubismMotion3Json = CubismMotion3Json.LoadFrom(File.ReadAllText(MotionPath));
                                AnimationClip animationClip = cubismMotion3Json.ToAnimationClip(new AnimationClip
                                {
                                    legacy = true
                                }, false, false, false, null);
                                var motionName = motions[i][j].File.Substring(0, motions[i][j].File.Length - 13);
                                animationClip.name = motionName;
                                animation.AddClip(animationClip, animationClip.name);
                                animationClips.Add(animationClip.name);
                                //animation.Blend(animationClip.name);
                                if ((
                                    motionName.StartsWith("Idle") ||
                                    motionName.StartsWith("idle") ||
                                    motionName.StartsWith("motions/idle") ||
                                    motionName.StartsWith("motions/Idle")
                                    ))
                                {
                                    animation.RemoveClip(animationClip);
                                    animationClip.wrapMode = WrapMode.Loop;
                                    animation.AddClip(animationClip, animationClip.name);
                                    animation.Blend(animationClip.name);
                                }
                            }
                        }
                    }
                    else
                    {
                        var motionPath = modelD + "/motions";
                        if (Directory.Exists(motionPath))
                        {
                            string[] array = (from s in Directory.GetFileSystemEntries(motionPath, "*.*", SearchOption.TopDirectoryOnly)
                                              where s.EndsWith(".motion3.json", StringComparison.InvariantCultureIgnoreCase)
                                              select s).ToArray();
                            Array.Sort(array);
                            foreach (string text in array)
                            {
                                try
                                {
                                    CubismMotion3Json cubismMotion3Json = CubismMotion3Json.LoadFrom(File.ReadAllText(text));
                                    AnimationClip animationClip = cubismMotion3Json.ToAnimationClip(new AnimationClip
                                    {
                                        legacy = true
                                    }, false, false, false, null);
                                    var motionName = Path.GetFileNameWithoutExtension(text);
                                    animationClip.name = motionName;
                                    animation.AddClip(animationClip, animationClip.name);
                                    animationClips.Add(animationClip.name);
                                    if ((
                                        motionName.StartsWith("Idle") ||
                                        motionName.StartsWith("idle")
                                        ))
                                    {
                                        animation.RemoveClip(animationClip);
                                        animationClip.wrapMode = WrapMode.Loop;
                                        animation.AddClip(animationClip, animationClip.name);
                                        animation.Blend(animationClip.name);
                                    }
                                }
                                catch (Exception err)
                                {
                                    Debug.Log(err.Message);
                                }
                            }
                        }
                    }

                    //处理姿势
                    var pose3Json = model3Json.Pose3Json;
                    if (pose3Json != null)
                    {
                        var groups = pose3Json.Groups;
                        var parts = model.Parts;
                        for (var groupIndex = 0; groupIndex < groups.Length; ++groupIndex)
                        {
                            var group = groups[groupIndex];
                            if (group == null)
                            {
                                continue;
                            }

                            for (var partIndex = 0; partIndex < group.Length; ++partIndex)
                            {
                                var part = parts.FindById(group[partIndex].Id);

                                if (part == null)
                                {
                                    continue;
                                }

                                var posePart = part.gameObject.GetComponent<CubismPosePart>();

                                if (posePart == null)
                                {
                                    posePart = part.gameObject.AddComponent<CubismPosePart>();
                                }

                                posePart.GroupIndex = groupIndex;
                                posePart.PartIndex = partIndex;
                                posePart.Link = group[partIndex].Link;
                            }
                        }
                        model.GetComponent<CubismPoseController>().Refresh();
                    }

                    //var ModelDrive = model.gameObject.AddComponent<Live2DModelDrive>();
                    //ModelDrive.Config = config;
                    //ModelDrive.Animation = animation;
                    //ModelDrive.AnimationClips = animationClips;
                    //ModelDrive.IsRemoteDownload = isRemote;
                    //ModelDrive.Live2DModel = model;
                    model.transform.SetParent(parent.transform, false);
                    //parent.GetComponent<Live2DModelProxy>().Drive = ModelDrive;
                    return model;
                }
                catch (Exception err)
                {
                    Debug.LogError(err);
                    //Globle.DebugLog(Tag, err.Message, true);
                    DestroyImmediate(parent);
                    throw new Exception(err.Message);
                    //Globle.AddDataLog("Model", Globle.LanguageController.GetLang("LOG.ModelAddationException", err.Message));
                }
            }
            else
            {
                DestroyImmediate(parent);
                throw new Exception("LOG.FileUnisset");
            }
        }
        catch (Exception err)
        {
            DestroyImmediate(parent);
            Debug.LogError(err);
            //Globle.DebugLog(Tag, err.Message, true);
            //Globle.AddDataLog("Model", Globle.LanguageController.GetLang("LOG.ModelAddationException", err.Message));
        }
        return null;
    }


    /// <summary>
    /// 从指定路径读取文件
    /// </summary>
    /// <param name="assetType">文件类型</param>
    /// <param name="absolutePath">文件绝对路径</param>
    /// <returns></returns>
    public static object BuiltinLoadAssetAtPath(Type assetType, string absolutePath)
    {
        if (assetType == typeof(byte[]))
        {
            return File.ReadAllBytes(absolutePath);
        }
        if (assetType == typeof(string))
        {
            return File.ReadAllText(absolutePath);
        }
        if (assetType == typeof(Texture2D))
        {
            Texture2D texture2D = new Texture2D(1, 1);
            texture2D.LoadImage(File.ReadAllBytes(absolutePath));
            return texture2D;
        }
        throw new NotSupportedException();
    }

    /// <summary>
    /// 模型信息
    /// </summary>
    public struct Live2DModelConfig
    {
        public string Name;
        public string ModelName;
        public string Path;
        public string SPath;
        public string DirectoryName;
    }
}
