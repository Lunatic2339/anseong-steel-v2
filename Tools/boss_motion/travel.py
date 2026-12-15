"""Distance-driven locomotion, arrival and the low, single beat in act one."""
from math import cos, pi, sin

import pattern01
from pattern01 import POSES, READY, STEP

AC = next(row[1:] for row in POSES if row[0] == 209)
SOLE=(.565,.348,0)
def static(end):
    return [(1,*SOLE),(end,*SOLE)]

def pose(f,body,hand,direction,edge,left,shoulders):
    return (f,*body,*hand,*direction,*edge,*left,*shoulders)

def shifted(f,body,hand,left,direction=(0,0,0)):
    v=list(READY)
    for start,delta in [(0,body),(9,hand),(12,direction),(18,left)]:
        for k,x in enumerate(delta):
            v[start+k]+=x
    return (f,*v)

STRIDE_METRES = 12.6  # One complete left/right cycle. Match FoundryDuel.WalkCycles.

def gait(f,dx,dz):
    # Stance is half the cycle at exactly the negative velocity of the moving root.
    # Swing ends with the same tangential velocity, so there is no planted-foot jerk.
    t=(f-1)/42
    def sole(phase,sign):
        u=(t+phase)%1
        q=max(0.,2*u-1)
        s=.25-u+q*q*(3-2*q)
        a=s*STRIDE_METRES/(35/2.537)
        # Both boots pass the same neutral point. Only a true sidestep needs
        # extra room on the inside for the armoured ankles to clear each other.
        width=.585 if dx else .36
        height=(.125 if dx else .158)*sin(q*pi)**2*(1+.23*cos(q*pi))
        return (width+sign*dx*a, .052+dz*a, height)
    return sole(0,1),sole(.5,-1)

def boost_feet(f):
    # Lift the trailing leg first. Change the split in flight, then extend
    # the leading foot to meet the yard just before the torso absorbs impact.
    u=max(0.,min(1.,(f-12)/41))
    flight=sin(pi*u)**2
    tail=sin(pi*u**.81)**2
    return ((.565-.184*flight,.348-.235*flight,.177*flight),
            (.565-.153*tail,-.242-.188*tail,.259*tail))

def walk(dx,dz):
    poses=[]
    for f in (1,4,8,11,15,19,22,25,29,32,36,40,43):
        a=2*pi*(f-1)/42
        side=sin(a)*(.081 if dx else .048)
        w=dz*cos(a-.16)
        z=(.028 if dx else .037)-.03*cos(2*a-.72)
        # The advancing hip follows the leg. The opposite shoulder carries
        # the weapon forward, with a small delay as the new foot takes load.
        carry=dz*cos(a-.42)
        poses.append(shifted(f,
         (.042+side,-.016+dz*.028,z,10-6.8*w,6+5.4*carry,2.3+dz*1.6+1.1*cos(2*a),2+side*31,.8*w,1.1),
         (.044+side*.68,.033+dz*.035+.078*carry,z-.008-.016*w),
         (.044+side*.7,-.048-.124*carry,z-.02+.024*w),
         (-.017*carry,.21+.052*carry,-.05+.031*sin(a))))
    return {'poses': poses,'step': static(43),'direction': (dx,dz)}

def clips():
    base={'poses': POSES,'step': STEP,'hits': [67,151],'open': 209,'recover': 246,'marks': pattern01.MARKS}
    ready=[(1,*READY),shifted(22,(.017,.013,-.018,.5,-1,1,-.8,-1,1),(.01,.017,-.031),(.009,.017,-.02),(-.012,.015,.012)),
           shifted(46,(-.019,-.008,.011,-1,1,-1,.7,1,-1),(-.015,-.012,.017),(-.01,.005,.014),(.006,-.017,-.01)),(67,*READY)]
    arrival=[(1,*AC), (10,*AC),
            pose(21,(-.09,.12,1.115,-11,-16,20,-8,0,2),(-.91,.527,1.19),(-.33,.885,-.297),(-.14,-.29,-.94),(.882,.467,1.195),(18,-6,-.51,14,-7)),
            pose(32,(-.08,.041,1.245,-14,-19,11,-6,-2,-1),(-.845,.561,1.41),(.046,.971,-.137),(.05,-.113,-.99),(.801,.348,1.35),(20,-5,-.49,14,-6)),
            pose(44,(-.052,.049,1.358,-11,-18,1,-3,0,-4),(-.777,.607,1.62),(.846,.469,.35),(.219,.454,-.863),(.764,.289,1.437),(24,-2,-.55,14,-3)),
            shifted(51,(0,-.006,.015,-.6,-1,-1,-.3,0,-.5),(.006,-.014,.034),(-.009,0,.02),(-.01,.082,.024)), (58,*READY)]
    boost=[(1,*READY),
       shifted(7,(-.04,.03,-.05,-1,-2,6,-2,-6,3),(-.012,.004,-.067),(-.01,.094,-.07)),
       pose(13,(-.125,.132,1.139,-19,-24,26,-11,-14,9),(-.879,.541,1.303),(.741,.433,.42),(.15,.667,-.73),(.694,.674,1.33),(21,-7,-.49,19,-2)),
       pose(23,(-.107,.164,1.242,-13,-18,22,-16,-9,3),(-.888,.493,1.421),(.727,.536,.421),(.156,.678,-.699),(.833,.651,1.447),(22,-5,-.43,18,1)),
       pose(40,(.011,.113,1.266,-8,-8,14,-5,2,0),(-.764,.644,1.542),(.818,.391,.405),(.155,.621,-.72),(.925,.33,1.484),(24,-2,-.49,9,-1)),
       pose(51,(.119,.063,1.154,-1,-5,19,8,2,10),(-.678,.675,1.405),(.839,.348,.39),(.172,.591,-.793),(.978,.246,1.255),(27,-5,-.55,7,-7)),
       shifted(58,(.049,.017,-.061,3,4,4,3,2,3),(.044,.015,-.062),(.055,0,-.051),(-.031,.082,.032)),
       (64,*READY)]
    # Hand and edge stay below the heavy overhead silhouette of the first pattern.
    low=[(1,*READY),
       shifted(12,(.018,.019,-.04,1,1,4,1,0,1),(.023,.012,-.042),(.027,.051,-.044)),
       pose(25,(-.103,.124,1.214,-15,-22,18,-6,-3,4),(-.83,.561,1.293),(.364,.906,.019),(.047,.022,-.986),(.724,.583,1.427),(21,-5,-.52,18,-3)),
       pose(38,(-.199,.046,1.134,-20,-29,27,-12,-4,3),(-.976,.324,1.142),(-.211,.957,-.188),(-.111,-.204,-.962),(.518,.852,1.523),(13,-7,-.55,24,2)),
       pose(49,(-.209,.037,1.122,-23,-35,31,-15,-4,2),(-1.013,.161,1.077),(-.53,.817,-.248),(-.215,-.318,-.891),(.409,.929,1.614),(9,-9,-.485,26,5)),
       pose(57,(-.13,.096,1.143,-19,-31,28,-13,-2,3),(-1.03,.258,1.137),(-.616,.752,-.201),(-.098,-.151,-.98),(.491,.847,1.515),(11,-8,-.44,23,1)),
       pose(63,(-.016,.17,1.187,-8,-18,24,-8,1,4),(-1.036,.527,1.323),(-.544,.834,-.087),(.409,.23,-.865),(.783,.614,1.398),(16,-5,-.35,16,-3)),
       pose(67,(.071,.235,1.228,4,1,16,1,1,1),(-.817,.771,1.576),(-.089,.977,.158),(.756,.122,-.533),(.946,.331,1.395),(23,-1,-.36,8,-5)),
       pose(70,(.128,.276,1.261,11,14,11,6,1,-1),(-.619,.871,1.796),(.472,.86,.181),(.762,-.355,-.472),(.98,.116,1.452),(29,4,-.35,1,-4)),
       pose(73,(.16,.275,1.267,14,18,10,9,1,-2),(-.569,.898,1.843),(.627,.742,.121),(.718,-.537,-.345),(.981,.087,1.47),(29,5,-.287,0,-4)),
       pose(78,(.116,.212,1.289,7,10,8,5,0,-3),(-.655,.858,1.767),(.298,.949,-.116),(.785,-.29,-.422),(.959,.125,1.477),(27,2,-.3,4,-4)),
       pose(86,(-.014,.095,1.291,-3,-6,5,-2,-3,-2),(-.946,.571,1.48),(-.274,.923,-.246),(.664,.043,-.672),(.871,.273,1.429),(17,-5,-.42,10,-4)),
       pose(97,(-.156,.021,1.153,-12,-19,17,-11,-6,15),(-1.1,.286,1.239),(-.685,.655,-.292),(.1,-.257,-.946),(.797,.395,1.259),(10,-8,-.421,15,-6)),
       (111,*AC)]
    low.extend((f-98,*row) for f,*row in POSES if f>209)
    return {'cross':base,'ready':{'poses': ready,'step': static(67)},
            'arrival':{'poses': arrival,'step': static(58)},
            'walk':walk(0,1),'back':walk(0,-1),'left':walk(-1,0),'right':walk(1,0),
            'boost':{'poses': boost,'step': static(64)},
            'lunge':{'poses': low,'step': static(203),'hits': [70],'open': 111,'recover': 148}}
