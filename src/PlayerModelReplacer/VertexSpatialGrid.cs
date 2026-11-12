using System;
using System.Collections.Generic;
using UnityEngine;

namespace MikuPlayerReplacer
{
    // Query candidates only; the caller retains its exact distance test and
    // weighting. Preserve source order so coincident vertices keep stable ties.
    internal sealed class VertexSpatialGrid
    {
        private readonly float _cellSize;
        private readonly Dictionary<Vector3Int,List<int>> _cells=new Dictionary<Vector3Int,List<int>>();
        private readonly Dictionary<int,int> _order=new Dictionary<int,int>();
        private readonly Comparison<int> _compare;
        public VertexSpatialGrid(Vector3[] vertices,int[] sources,float radius)
        {
            if(radius<=0)throw new ArgumentOutOfRangeException("radius");
            _cellSize=radius;_compare=(a,b)=>_order[a].CompareTo(_order[b]);
            for(int i=0;i<sources.Length;i++)
            {
                int index=sources[i];_order[index]=i;var cell=Cell(vertices[index]);List<int> values;
                if(!_cells.TryGetValue(cell,out values))_cells[cell]=values=new List<int>();
                values.Add(index);
            }
        }
        private Vector3Int Cell(Vector3 p)
        {return new Vector3Int(Mathf.FloorToInt(p.x/_cellSize),Mathf.FloorToInt(p.y/_cellSize),Mathf.FloorToInt(p.z/_cellSize));}
        public void Query(Vector3 point,List<int> candidates)
        {
            candidates.Clear();var cell=Cell(point);
            for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++)
            {
                List<int> values;
                if(_cells.TryGetValue(new Vector3Int(cell.x+x,cell.y+y,cell.z+z),out values))candidates.AddRange(values);
            }
            candidates.Sort(_compare);
        }
    }
}
