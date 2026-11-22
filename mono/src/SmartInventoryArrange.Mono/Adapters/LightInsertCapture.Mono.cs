using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal sealed partial class InventoryTransaction
{
    // The local planner only translates existing poses and enumerates allowed
    // incoming masks. No catalogue, scoring, state or display-name snapshot.
    internal sealed class LightInsertPage
    {
        private sealed record Item(GameItem Native,string Identifier,int Serial,int Units,int X,int Y,int Width,int Height,
            int Orientation,bool Flipped,string Mask,bool Movable,bool Host);
        internal readonly record struct Reads(int GridCells,int MaskCells,int Anchored,int Removable,int ItemTypes);
        internal LayoutProblem Problem {get;}
        internal Placement[] Originals {get;}
        internal Reads NativeReads {get;}
        private readonly Dictionary<string,Item> _byId;
        private readonly GameGridInventory _grid;
        private readonly Item[] _native;
        private readonly int _x,_y,_orientation;
        private readonly bool _flipped,_preserve;
        private readonly int _rules;

        private LightInsertPage(GameGridInventory grid,LayoutProblem problem,Placement[] originals,Item[] native,
            int x,int y,int orientation,bool flipped,bool preserve,int rules,Reads reads,Dictionary<string,Item> byId)
        {_grid=grid;Problem=problem;Originals=originals;_native=native;_x=x;_y=y;_orientation=orientation;_flipped=flipped;_preserve=preserve;_rules=rules;NativeReads=reads;_byId=byId;}

        internal static IEnumerable<int> Steps(GameGridInventory grid,bool preserve,Action<LightInsertPage> complete)
        {
            NativeIdentity.AssertMainThread();
            if(!InventorySortHelper.MaySort(grid)||!InventorySortHelper.CanSort(grid))
                throw new InvalidOperationException("Game reports this inventory cannot be sorted.");
            var shape=grid.inventoryShape??throw new InvalidOperationException("Inventory has no grid shape.");
            int width=shape.width,height=shape.height,x0=shape.minX,y0=shape.minY,rotation=shape.orientation,rules=FixedRules.Revision;
            bool flipped=shape.flipped;
            var usable=new bool[width,height];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)usable[x,y]=shape.Get(x+x0,y+y0)==0;
            var children=grid.childItems.ToArray();
            var counts=new Dictionary<(string,int),int>();
            foreach(var item in children)
            {
                if(item==null)throw new InvalidOperationException("Missing resident in lightweight inventory capture.");
                var key=(item.identifier,item.uniqueId);
                counts[key]=counts.GetValueOrDefault(key)+1;
            }
            var native=new Item[children.Length];var byId=new Dictionary<string,Item>(children.Length,StringComparer.Ordinal);
            var movable=new List<(LayoutItem Model,Placement Pose)>(children.Length);
            var fixedItems=new List<Placement>();
            int maskCells=0,anchors=0,removables=0,types=0;
            for(int i=0;i<children.Length;i++)
            {
                var item=children[i];
                var seen=ReadItem(grid,item,preserve,ref maskCells,ref anchors,ref removables,ref types,out var mask);
                native[i]=seen;
                if(!seen.Host)
                {
                    string id=InstanceIdentity.From(seen.Identifier,seen.Serial,i,counts[(seen.Identifier,seen.Serial)]);
                    byId.Add(id,seen);
                    var actual=mask!.Value;int x=seen.X+actual.OffsetX-x0,y=seen.Y+actual.OffsetY-y0;
                    bool rotated=actual.Mask.Width>actual.Mask.Height;
                    if(!seen.Movable)
                        fixedItems.Add(new(id,x,y,seen.Orientation,actual.Mask,"~fixed",false));
                    else
                        movable.Add((new LayoutItem{StableId=id,ItemId=seen.Identifier,OriginalMask=actual.Mask,OriginalX=x,OriginalY=y,
                            OriginalOrientation=seen.Orientation,Orientations=new[]{new Orientation(seen.Orientation,actual.Mask,rotated)}},
                            new Placement(id,x,y,seen.Orientation,actual.Mask,"~unknown",rotated)));
                }
                yield return 0;
                NativeIdentity.AssertMainThread();
            }
            // Full capture sorts resident IDs before planning. Keep that exact
            // order (also when equal item IDs have duplicate native serials).
            movable.Sort((a,b)=>string.CompareOrdinal(a.Model.StableId,b.Model.StableId));
            fixedItems.Sort((a,b)=>string.CompareOrdinal(a.StableId,b.StableId));
            var problem=new LayoutProblem{Width=width,Height=height,Usable=usable,Items=movable.Select(m=>m.Model).ToArray(),Fixed=fixedItems};
            var originals=movable.Select(m=>m.Pose).ToArray();
            DeterministicSolver.ValidateProblem(problem);
            if(!Native34Solver.ValidateLayout(problem,originals))
                throw new InvalidOperationException("Lightweight inventory geometry is not a legal original layout.");
            complete(new(grid,problem,originals,native,x0,y0,rotation,flipped,preserve,rules,new(width*height,maskCells,anchors,removables,types),byId));
        }

        // Re-read material inputs before any native mutation. Native slot
        // validations and transfer-state verification are separate commit checks.
        internal void AssertCurrent()
        {
            NativeIdentity.AssertMainThread();
            var shape=_grid.inventoryShape;
            var members=_grid.childItems;
            if(_rules!=FixedRules.Revision||shape==null||shape.width!=Problem.Width||shape.height!=Problem.Height||
                shape.minX!=_x||shape.minY!=_y||shape.orientation!=_orientation||shape.flipped!=_flipped||
                members.Count!=_native.Length)
                throw new OperationCanceledException("Lightweight page fingerprint changed.");
            for(int y=0;y<Problem.Height;y++)for(int x=0;x<Problem.Width;x++)
                if((shape.Get(x+_x,y+_y)==0)!=Problem.Usable[x,y])throw new OperationCanceledException("Lightweight page usable cells changed.");
            int cells=0,anchors=0,moves=0,types=0;
            for(int i=0;i<_native.Length;i++)
            {
                var item=members[i];
                if(!ReferenceEquals(item,_native[i].Native)||ReadItem(_grid,item,_preserve,ref cells,ref anchors,ref moves,ref types,out _)!=_native[i])
                    throw new OperationCanceledException("Lightweight page resident changed.");
            }
        }

        internal void ApplyLocal(IReadOnlyList<Placement> residents,int expectedMoves)
        {
            AssertCurrent();
            if(!Native34Solver.ValidateLayout(Problem,residents))throw new InvalidOperationException("Invalid lightweight translation.");
            var originals=Originals.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
            var ignore=Originals.Select(p=>_byId[p.StableId].Native).ToList();
            var changes=new List<(GameItem Item,GridShape Shape)>();
            foreach(var p in residents)
            {
                var old=originals[p.StableId];var saved=_byId[p.StableId];
                if(old.GameOrientation!=p.GameOrientation||old.Mask.Signature!=p.Mask.Signature)
                    throw new InvalidOperationException("Lightweight translation changed a native pose.");
                if(p.X==old.X&&p.Y==old.Y)continue;
                var target=new GridShapeBuilder(saved.Native.modifiedShape).SetPosition(saved.X+p.X-old.X,saved.Y+p.Y-old.Y).Build();
                if(!_grid.CheckShapePlacement(saved.Native,target,ignore))throw new InvalidOperationException("Native collision rejected local translation.");
                changes.Add((saved.Native,target));
            }
            if(changes.Count!=expectedMoves)throw new InvalidOperationException("Local translation move count changed.");
            AssertCurrent();
            foreach(var change in changes)change.Item.modifiedShape=change.Shape;
            foreach(var change in changes)
                if(!_grid.CheckInventorySlotStillValid(change.Item,change.Shape,change.Item.modifiedState))
                    throw new InvalidOperationException("Native slot rejected local translation.");
        }

        internal void AssertResidents(IReadOnlyList<Placement> residents)
        {
            foreach(var p in residents.Concat(Problem.Fixed))
            {
                var old=_byId[p.StableId];
                if(!ReferenceEquals(old.Native.parentInventory,_grid)||old.Native.modifiedShape.flipped!=old.Flipped||
                    !MatchesInsertTarget(old.Native,p,_grid))
                    throw new InvalidOperationException("Lightweight commit changed an unapproved resident pose.");
            }
        }

        private static Item ReadItem(GameGridInventory grid,GameItem item,bool preserve,ref int scanned,ref int anchors,ref int removables,
            ref int categories,out NativeMask? mask)
        {
            var shape=item.modifiedShape??throw new InvalidOperationException("Resident has no shape.");
            string id=item.identifier;
            int x=shape.minX,y=shape.minY,w=shape.globalWidth,h=shape.globalHeight;
            var occupied=new List<Cell>();
            int minX=int.MaxValue,minY=int.MaxValue;
            scanned+=w*h;
            for(int yy=0;yy<h;yy++)for(int xx=0;xx<w;xx++)
                if(shape.Get(x+xx,y+yy)!=0)
                {occupied.Add(new(xx,yy));minX=Math.Min(minX,xx);minY=Math.Min(minY,yy);}
            bool host=occupied.Count==0&&ExpandedStorageHost.IsKnownId(id);
            if(!host&&occupied.Count==0)throw new InvalidOperationException("Item has an empty collision mask.");
            mask=host?null:new NativeMask(ShapeMask.FromScannedRows(occupied,minX,minY),minX,minY);
            if(!ReferenceEquals(item.parentInventory,grid))throw new OperationCanceledException("Lightweight resident no longer has this page as parent.");
            bool movable=false;
            if(!host)
            {
                anchors++;
                if(!NativeRules.IsAnchored(item))
                {
                    removables++;
                    movable=item.MayRemove();
                    if(movable&&preserve){categories++;movable=!FixedRules.PreserveGeometry(item);}
                }
            }
            return new(item,id,item.uniqueId,item.unitCount,x,y,w,h,shape.orientation,shape.flipped,mask?.Mask.Signature??"",movable,host);
        }
    }

    internal static LayoutItem CaptureInsertGeometryModel(GameItem item,string id,bool defaultOrientation)
    {
        // Native type codes constrain incoming direction (e.g. FIREARM and
        // supply crate), but are not passed to solver scoring or instance order.
        var categories=Categories(item);
        return new(){StableId=id,ItemId=item.identifier,Categories=categories,
            Orientations=DefaultOrientationPolicy.Allowed(defaultOrientation,SupplyCrateOrientationPolicy.Allowed(categories,
                BuildOrientations(item.modifiedShape)),categories)};
    }
}
