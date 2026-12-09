using LacVietGenealogy.Core.Entities;

namespace LacVietGenealogy.API.Services
{
    /// <summary>
    /// Thuật toán tính danh xưng theo huyết thống Việt Nam.
    /// Tham khảo logic từ giapha-os (github.com/homielab/giapha-os).
    /// </summary>
    public static class KinshipCalculator
    {
        // Bảng danh xưng trực hệ vế trên
        private static readonly string[] Ancestors = ["", "Bố/Mẹ", "Ông/Bà", "Cụ", "Kỵ", "Sơ", "Tiệm", "Tiểu", "Di", "Diễn"];
        // Bảng danh xưng trực hệ vế dưới  
        private static readonly string[] Descendants = ["", "Con", "Cháu", "Chắt", "Chít", "Chút", "Chét", "Chót", "Chẹt"];

        public class KinshipResult
        {
            public string ACallsB { get; set; } = "Không rõ";
            public string BCallsA { get; set; } = "Không rõ";
            public string Description { get; set; } = "";
            public int Distance { get; set; } = 0;
            public List<string> PathLabels { get; set; } = new();
        }

        private class PersonNode
        {
            public Guid Id { get; set; }
            public string FullName { get; set; } = "";
            public int Gender { get; set; } // 0=male, 1=female
            public int? BirthYear { get; set; }
            public int? BirthOrder { get; set; }
        }

        public static KinshipResult Calculate(
            Guid fromId,
            Guid toId,
            List<Member> members,
            List<ParentChildRelationship> parentChildRels,
            List<SpouseRelationship> spouseRels)
        {
            var personMap = members.ToDictionary(m => m.Id, m => new PersonNode
            {
                Id = m.Id,
                FullName = m.FullName,
                Gender = m.Gender,
                BirthYear = m.BirthDateSolar?.Year,
                BirthOrder = m.BirthOrder
            });

            if (!personMap.TryGetValue(fromId, out var personA) || !personMap.TryGetValue(toId, out var personB))
            {
                return new KinshipResult
                {
                    ACallsB = "Không rõ",
                    BCallsA = "Không rõ",
                    Description = "Không tìm thấy thành viên"
                };
            }

            if (fromId == toId)
                return new KinshipResult
                {
                    ACallsB = "Chính mình",
                    BCallsA = "Chính mình",
                    Description = "Cùng một người",
                    PathLabels = new() { personA.FullName }
                };

            var isSpouse = spouseRels.Any(s =>
                (s.HusbandId == fromId && s.WifeId == toId) ||
                (s.HusbandId == toId && s.WifeId == fromId));

            if (isSpouse)
            {
                return new KinshipResult
                {
                    ACallsB = GetSpouseTerm(personB.Gender),
                    BCallsA = GetSpouseTerm(personA.Gender),
                    Description = "Quan hệ vợ chồng",
                    Distance = 1,
                    PathLabels = new() { personA.FullName, "là vợ/chồng của", personB.FullName }
                };
            }

            var parentsOf = new Dictionary<Guid, List<Guid>>();

            foreach (var rel in parentChildRels)
            {
                if (!parentsOf.ContainsKey(rel.ChildId)) parentsOf[rel.ChildId] = new();
                parentsOf[rel.ChildId].Add(rel.ParentId);
            }

            var pathFromA = FindAncestors(fromId, parentsOf, personMap);
            var pathFromB = FindAncestors(toId, parentsOf, personMap);

            Guid? lca = null;
            int depthA = 0, depthB = 0;
            List<Guid> pathAToLca = new(), pathBToLca = new();

            foreach (var (ancestor, pathA) in pathFromA
                         .Where(pair => pathFromB.ContainsKey(pair.Key))
                         .OrderBy(pair => pair.Value.Count + pathFromB[pair.Key].Count)
                         .ThenBy(pair => GetSideRank(pair.Value, personMap))
                         .ThenBy(pair => GetSideRank(pathFromB[pair.Key], personMap))
                         .ThenBy(pair => pair.Key))
            {
                lca = ancestor;
                depthA = pathA.Count;
                depthB = pathFromB[ancestor].Count;
                pathAToLca = pathA;
                pathBToLca = pathFromB[ancestor];
                break;
            }

            if (lca.HasValue)
            {
                var bloodResult = ResolveKinship(
                    depthA, depthB, personA, personB, pathAToLca, pathBToLca, parentsOf, personMap);
                bloodResult.PathLabels = BuildPathLabels(fromId, toId, pathAToLca, pathBToLca, personMap);
                return bloodResult;
            }

            var spousesOfA = spouseRels
                .Where(rel => rel.HusbandId == fromId || rel.WifeId == fromId)
                .Select(rel => rel.HusbandId == fromId ? rel.WifeId : rel.HusbandId)
                .Distinct()
                .ToList();
            foreach (var spouseId in spousesOfA.Where(id => id != toId))
            {
                if (!personMap.TryGetValue(spouseId, out var intermediary)) continue;
                var bloodResult = Calculate(spouseId, toId, members, parentChildRels, new List<SpouseRelationship>());
                if (IsResolvedBloodResult(bloodResult))
                {
                    return new KinshipResult
                    {
                        ACallsB = AddSpouseSuffix(bloodResult.ACallsB, intermediary.Gender),
                        BCallsA = ToInLawTerm(bloodResult.BCallsA, personA.Gender, intermediary.Gender),
                        Description = $"Thông qua hôn nhân với {intermediary.FullName}",
                        Distance = bloodResult.Distance + 1,
                        PathLabels = new List<string> { personA.FullName, $"là vợ/chồng của {intermediary.FullName}" }
                            .Concat(bloodResult.PathLabels.Skip(1))
                            .ToList()
                    };
                }
            }

            var spousesOfB = spouseRels
                .Where(rel => rel.HusbandId == toId || rel.WifeId == toId)
                .Select(rel => rel.HusbandId == toId ? rel.WifeId : rel.HusbandId)
                .Distinct()
                .ToList();
            foreach (var spouseId in spousesOfB.Where(id => id != fromId))
            {
                if (!personMap.TryGetValue(spouseId, out var intermediary)) continue;
                var bloodResult = Calculate(fromId, spouseId, members, parentChildRels, new List<SpouseRelationship>());
                if (IsResolvedBloodResult(bloodResult))
                {
                    return new KinshipResult
                    {
                        ACallsB = ToInLawTerm(bloodResult.ACallsB, personB.Gender, intermediary.Gender),
                        BCallsA = AddSpouseSuffix(bloodResult.BCallsA, intermediary.Gender),
                        Description = $"Thông qua hôn nhân với {intermediary.FullName}",
                        Distance = bloodResult.Distance + 1,
                        PathLabels = bloodResult.PathLabels
                            .Concat(new[] { $"là vợ/chồng của {personB.FullName}", personB.FullName })
                            .ToList()
                    };
                }
            }

            return new KinshipResult
            {
                ACallsB = "Họ hàng xa",
                BCallsA = "Họ hàng xa",
                Description = "Không tìm thấy mối quan hệ",
                Distance = 0
            };
        }

        private static bool IsResolvedBloodResult(KinshipResult result)
        {
            return !string.IsNullOrWhiteSpace(result.Description)
                && result.Description != "Không tìm thấy mối quan hệ"
                && result.Description != "Không tìm thấy thành viên";
        }

        private static string GetSpouseTerm(int gender)
        {
            return gender switch
            {
                0 => "Chồng",
                1 => "Vợ",
                _ => "Vợ/Chồng"
            };
        }

        private static string AddSpouseSuffix(string term, int intermediaryGender)
        {
            var side = intermediaryGender switch
            {
                0 => "chồng",
                1 => "vợ",
                _ => "vợ/chồng"
            };

            return term switch
            {
                "Bố" or "Mẹ" or "Ông nội" or "Bà nội" or "Ông ngoại" or "Bà ngoại" => $"{term} {side}",
                "Anh" or "Chị" or "Em trai" or "Em gái" or "Bác" or "Bác gái" or "Chú" or "Cô" or "Cậu" or "Dì" => $"{term} {side}",
                "Anh họ" or "Chị họ" or "Em trai họ" or "Em gái họ" => $"{term} bên {side}",
                "Con" or "Cháu" or "Chắt" => $"{term} bên {side}",
                _ => term
            };
        }

        private static string ToInLawTerm(string term, int inLawGender, int intermediaryGender)
        {
            var suffix = inLawGender switch
            {
                0 => "rể",
                1 => "dâu",
                _ => "rể/dâu"
            };
            var side = intermediaryGender switch
            {
                0 => "bên chồng",
                1 => "bên vợ",
                _ => "bên vợ/chồng"
            };

            return term switch
            {
                "Anh" or "Chị" => inLawGender == 0 ? "Anh rể" : inLawGender == 1 ? "Chị dâu" : $"Anh/Chị {side}",
                "Em" or "Em trai" or "Em gái" => inLawGender == 0 ? "Em rể" : inLawGender == 1 ? "Em dâu" : $"Em {side}",
                "Con" => $"Con {suffix}",
                "Cháu" or "Chắt" => $"{term} {suffix}",
                _ => $"{term} {side}"
            };
        }

        private static Dictionary<Guid, List<Guid>> FindAncestors(
            Guid startId,
            Dictionary<Guid, List<Guid>> parentsOf,
            Dictionary<Guid, PersonNode> personMap)
        {
            // BFS từ startId lên trên, trả về map: ancestorId -> đường đi (list các bước, không gồm startId, gồm ancestorId)
            var visited = new Dictionary<Guid, List<Guid>>();
            var queue = new Queue<(Guid nodeId, List<Guid> path)>();
            visited[startId] = new List<Guid>(); // startId -> chính nó (depth=0)
            queue.Enqueue((startId, new List<Guid>()));

            while (queue.Count > 0)
            {
                var (current, path) = queue.Dequeue();
                if (!parentsOf.TryGetValue(current, out var parents)) continue;

                foreach (var parent in parents
                             .OrderBy(id => personMap.TryGetValue(id, out var person) ? person.Gender : 2)
                             .ThenBy(id => id))
                {
                    if (!visited.ContainsKey(parent))
                    {
                        var newPath = new List<Guid>(path) { parent };
                        visited[parent] = newPath;
                        queue.Enqueue((parent, newPath));
                    }
                }
            }
            return visited;
        }

        private static int GetSideRank(List<Guid> path, Dictionary<Guid, PersonNode> personMap)
        {
            if (path.Count == 0 || !personMap.TryGetValue(path[0], out var firstParent)) return 2;
            return firstParent.Gender switch { 0 => 0, 1 => 1, _ => 2 };
        }

        private static KinshipResult ResolveKinship(
            int depthA, int depthB,
            PersonNode? personA, PersonNode? personB,
            List<Guid> pathAToLca, List<Guid> pathBToLca,
            Dictionary<Guid, List<Guid>> parentsOf,
            Dictionary<Guid, PersonNode> personMap)
        {
            if (personA == null || personB == null)
                return new KinshipResult { ACallsB = "Không rõ", BCallsA = "Không rõ" };

            string genderB = GetGenderKey(personB.Gender);
            string genderA = GetGenderKey(personA.Gender);

            // 1. Trực hệ: A là tổ tiên của B (A chính là LCA)
            if (depthA == 0)
            {
                var firstChildId = pathBToLca.Count > 0 ? pathBToLca[0] : Guid.Empty;
                bool isPaternal = firstChildId != Guid.Empty && personMap.TryGetValue(firstChildId, out var fc) && fc.Gender == 0;

                var bCallsA = GetAncestorTerm(depthB, genderA, isPaternal);
                var aCallsB = GetDescendantTerm(depthB);
                return new KinshipResult { ACallsB = aCallsB, BCallsA = bCallsA, Description = "Quan hệ trực hệ", Distance = depthB };
            }

            // 2. Trực hệ: B là tổ tiên của A (B chính là LCA)
            if (depthB == 0)
            {
                var firstChildId = pathAToLca.Count > 0 ? pathAToLca[0] : Guid.Empty;
                bool isPaternal = firstChildId != Guid.Empty && personMap.TryGetValue(firstChildId, out var fc) && fc.Gender == 0;

                var aCallsB = GetAncestorTerm(depthA, genderB, isPaternal);
                var bCallsA = GetDescendantTerm(depthA);
                return new KinshipResult { ACallsB = aCallsB, BCallsA = bCallsA, Description = "Quan hệ trực hệ", Distance = depthA };
            }

            // 3. Quan hệ ngang hàng
            // Lấy nhánh gốc (con trực tiếp của LCA trên mỗi phía)
            Guid branchAId = depthA > 1 ? pathAToLca[depthA - 2] : personA.Id;
            Guid branchBId = depthB > 1 ? pathBToLca[depthB - 2] : personB.Id;

            personMap.TryGetValue(branchAId, out var branchA);
            personMap.TryGetValue(branchBId, out var branchB);

            // Xét thứ bậc theo ngày sinh / thứ bậc sinh
            bool? branchAIsSenior = IsSenior(branchA, branchB);

            bool isSameGen = depthA == depthB;

            if (isSameGen && depthA == 1)
            {
                var parentsA = parentsOf.TryGetValue(personA.Id, out var personAParents)
                    ? personAParents
                    : new List<Guid>();
                var parentsB = parentsOf.TryGetValue(personB.Id, out var personBParents)
                    ? personBParents
                    : new List<Guid>();
                var sharedParents = parentsA.Intersect(parentsB).ToList();
                var siblingDescription = sharedParents.Count > 1
                    ? "Anh/Chị/Em cùng cha và mẹ"
                    : sharedParents.Count == 1 && personMap.TryGetValue(sharedParents[0], out var sharedParent)
                        ? sharedParent.Gender == 0 ? "Anh/Chị/Em cùng cha"
                        : sharedParent.Gender == 1 ? "Anh/Chị/Em cùng mẹ"
                        : "Anh/Chị/Em cùng cha/mẹ"
                        : "Anh/Chị/Em";
                return BuildSiblingResult(genderA, genderB, branchAIsSenior, siblingDescription);
            }

            if (isSameGen && depthA >= 2)
            {
                // Cousin degree is based on the number of generations to the nearest common ancestor.
                return BuildCousinResult(genderA, genderB, branchAIsSenior, depthA - 1, 0);
            }

            return BuildUncleAuntResult(depthA, depthB, genderA, genderB, branchAIsSenior, pathAToLca, pathBToLca, personMap);
        }

        private static List<string> BuildPathLabels(
            Guid fromId,
            Guid toId,
            List<Guid> pathAToLca,
            List<Guid> pathBToLca,
            Dictionary<Guid, PersonNode> personMap)
        {
            var labels = new List<string> { personMap[fromId].FullName };
            var childId = fromId;

            foreach (var parentId in pathAToLca)
            {
                if (!personMap.TryGetValue(parentId, out var parent)) continue;
                labels.Add($"{GetParentRole(parent.Gender)} của {personMap[childId].FullName}: {parent.FullName}");
                childId = parentId;
            }

            foreach (var childPathId in pathBToLca.AsEnumerable().Reverse().Skip(1))
            {
                if (!personMap.TryGetValue(childPathId, out var child)) continue;
                labels.Add($"{GetChildRole(child.Gender)} của {personMap[childId].FullName}: {child.FullName}");
                childId = childPathId;
            }

            if (childId != toId) labels.Add(personMap[toId].FullName);
            return labels;
        }

        private static string GetAncestorTerm(int depth, string gender, bool isPaternal)
        {
            var side = isPaternal ? "nội" : "ngoại";
            if (depth == 1) return gender switch { "male" => "Bố", "female" => "Mẹ", _ => "Cha/Mẹ" };
            if (depth == 2)
            {
                string base2 = gender switch { "male" => "Ông", "female" => "Bà", _ => "Ông/Bà" };
                return $"{base2} {side}";
            }
            if (depth == 3)
            {
                string base3 = gender switch { "male" => "Cụ ông", "female" => "Cụ bà", _ => "Cụ" };
                return $"{base3} {side}";
            }

            var ancestorTerm = depth < Ancestors.Length ? Ancestors[depth] : $"Tổ đời {depth}";
            return $"{ancestorTerm} bên {side}";
        }

        private static string GetDescendantTerm(int depth)
        {
            return depth < Descendants.Length ? Descendants[depth] : $"Cháu đời {depth}";
        }

        private static string GetGenderKey(int gender) => gender switch
        {
            0 => "male",
            1 => "female",
            _ => "other"
        };

        private static string GetParentRole(int gender) => gender switch
        {
            0 => "Cha",
            1 => "Mẹ",
            _ => "Cha/Mẹ"
        };

        private static string GetChildRole(int gender) => gender switch
        {
            0 => "Con trai",
            1 => "Con gái",
            _ => "Con"
        };

        private static bool? IsSenior(PersonNode? a, PersonNode? b)
        {
            if (a == null || b == null) return null;
            if (a.BirthOrder.HasValue && b.BirthOrder.HasValue && a.BirthOrder.Value != b.BirthOrder.Value)
                return a.BirthOrder.Value < b.BirthOrder.Value;
            if (a.BirthYear.HasValue && b.BirthYear.HasValue && a.BirthYear.Value != b.BirthYear.Value)
                return a.BirthYear.Value < b.BirthYear.Value;
            return null;
        }

        private static KinshipResult BuildSiblingResult(
            string genderA,
            string genderB,
            bool? aIsSenior,
            string relationshipDescription)
        {
            if (aIsSenior == true)
            {
                return new KinshipResult
                {
                    ACallsB = GetYoungerSiblingTerm(genderB),
                    BCallsA = GetOlderSiblingTerm(genderA),
                    Description = relationshipDescription,
                    Distance = 2
                };
            }

            if (aIsSenior == false)
            {
                return new KinshipResult
                {
                    ACallsB = GetOlderSiblingTerm(genderB),
                    BCallsA = GetYoungerSiblingTerm(genderA),
                    Description = relationshipDescription,
                    Distance = 2
                };
            }

            return new KinshipResult
            {
                ACallsB = "Anh/Chị/Em (chưa rõ thứ bậc)",
                BCallsA = "Anh/Chị/Em (chưa rõ thứ bậc)",
                Description = $"{relationshipDescription} - chưa đủ dữ liệu thứ bậc",
                Distance = 2
            };
        }

        private static KinshipResult BuildCousinResult(
            string genderA,
            string genderB,
            bool? branchAIsSenior,
            int cousinDegree,
            int removedGenerations)
        {
            var degreeLabel = cousinDegree == 1 ? "Anh/Chị/Em họ" : $"Anh/Chị/Em họ bậc {cousinDegree}";
            if (removedGenerations > 0) degreeLabel += $" lệch {removedGenerations} đời";
            var distance = (cousinDegree + 1) * 2 + removedGenerations;

            if (branchAIsSenior == true)
            {
                string aCallsB = GetYoungerSiblingTerm(genderB) + " họ";
                string bCallsA = GetOlderSiblingTerm(genderA) + " họ";
                return new KinshipResult { ACallsB = aCallsB, BCallsA = bCallsA, Description = degreeLabel, Distance = distance };
            }

            if (branchAIsSenior == false)
            {
                string aCallsB = GetOlderSiblingTerm(genderB) + " họ";
                string bCallsA = GetYoungerSiblingTerm(genderA) + " họ";
                return new KinshipResult { ACallsB = aCallsB, BCallsA = bCallsA, Description = degreeLabel, Distance = distance };
            }

            return new KinshipResult
            {
                ACallsB = $"{degreeLabel} (chưa rõ thứ bậc)",
                BCallsA = $"{degreeLabel} (chưa rõ thứ bậc)",
                Description = $"{degreeLabel} - chưa đủ dữ liệu thứ bậc",
                Distance = distance
            };
        }

        private static string GetOlderSiblingTerm(string gender) => gender switch
        {
            "male" => "Anh",
            "female" => "Chị",
            _ => "Anh/Chị"
        };

        private static string GetYoungerSiblingTerm(string gender) => gender switch
        {
            "male" => "Em trai",
            "female" => "Em gái",
            _ => "Em"
        };

        private static KinshipResult BuildUncleAuntResult(
            int depthA, int depthB,
            string genderA, string genderB,
            bool? branchAIsSenior,
            List<Guid> pathAToLca,
            List<Guid> pathBToLca,
            Dictionary<Guid, PersonNode> personMap)
        {
            var generationGap = Math.Abs(depthA - depthB);
            if (generationGap == 1 && Math.Min(depthA, depthB) == 1)
            {
                if (depthA < depthB)
                {
                    var isPaternal = IsPaternalSide(pathBToLca, personMap);
                    return new KinshipResult
                    {
                        ACallsB = GetDescendantTerm(2),
                        BCallsA = GetUncleAuntTerm(genderA, isPaternal, branchAIsSenior),
                        Description = "Quan hệ bác/chú/cô/cậu/dì - cháu",
                        Distance = depthA + depthB
                    };
                }

                var reverseIsPaternal = IsPaternalSide(pathAToLca, personMap);
                bool? isOlderThanSibling = branchAIsSenior.HasValue ? !branchAIsSenior.Value : null;
                return new KinshipResult
                {
                    ACallsB = GetUncleAuntTerm(genderB, reverseIsPaternal, isOlderThanSibling),
                    BCallsA = GetDescendantTerm(2),
                    Description = "Quan hệ cháu - bác/chú/cô/cậu/dì",
                    Distance = depthA + depthB
                };
            }

            var lowerGenerationDepth = Math.Min(depthA, depthB);
            var cousinDegree = Math.Max(0, lowerGenerationDepth - 1);
            var degreeDescription = cousinDegree == 0
                ? "Họ hàng ngoài trực hệ"
                : cousinDegree == 1 ? "Anh/Chị/Em họ" : $"Anh/Chị/Em họ bậc {cousinDegree}";
            var isAInOlderGeneration = depthA < depthB;
            var otherSide = IsPaternalSide(isAInOlderGeneration ? pathBToLca : pathAToLca, personMap);

            if (isAInOlderGeneration)
            {
                return new KinshipResult
                {
                    ACallsB = $"{GetDescendantTerm(generationGap + 1)} họ",
                    BCallsA = GetExtendedOlderRelativeTerm(genderA, otherSide, branchAIsSenior, generationGap, cousinDegree),
                    Description = $"{degreeDescription}, lệch {generationGap} thế hệ",
                    Distance = depthA + depthB
                };
            }

            bool? bIsOlderThanSibling = branchAIsSenior.HasValue ? !branchAIsSenior.Value : null;
            return new KinshipResult
            {
                ACallsB = GetExtendedOlderRelativeTerm(genderB, otherSide, bIsOlderThanSibling, generationGap, cousinDegree),
                BCallsA = $"{GetDescendantTerm(generationGap + 1)} họ",
                Description = $"{degreeDescription}, lệch {generationGap} thế hệ",
                Distance = depthA + depthB
            };
        }

        private static bool IsPaternalSide(List<Guid> pathToAncestor, Dictionary<Guid, PersonNode> personMap)
        {
            return pathToAncestor.Count > 0
                && personMap.TryGetValue(pathToAncestor[0], out var parent)
                && parent.Gender == 0;
        }

        private static string GetExtendedOlderRelativeTerm(
            string gender,
            bool isPaternal,
            bool? isOlderThanSibling,
            int generationGap,
            int cousinDegree)
        {
            var baseTerm = GetUncleAuntTerm(gender, isPaternal, isOlderThanSibling);
            if (generationGap == 1 && cousinDegree == 0) return $"{baseTerm} họ";

            var generationPrefix = gender switch
            {
                "male" => "Ông",
                "female" => "Bà",
                _ => "Ông/Bà"
            };
            return $"{generationPrefix} {char.ToLowerInvariant(baseTerm[0])}{baseTerm.Substring(1)} họ (lệch {generationGap} đời)";
        }

        private static string GetUncleAuntTerm(string gender, bool isPaternal, bool? isOlderThanSibling)
        {
            if (!isPaternal)
                return gender switch { "male" => "Cậu", "female" => "Dì", _ => "Cậu/Dì" };

            if (gender == "female")
            {
                return isOlderThanSibling switch
                {
                    true => "Bác gái",
                    false => "Cô",
                    null => "Bác gái/Cô"
                };
            }

            if (gender != "male") return "Bác/Chú/Cô";

            return isOlderThanSibling switch
            {
                true => "Bác",
                false => "Chú",
                null => "Bác/Chú (chưa rõ thứ bậc)"
            };
        }
    }
}
