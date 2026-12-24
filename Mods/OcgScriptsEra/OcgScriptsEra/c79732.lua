-- RDM－リバース・デザイア・メイティング / Rank-Down-Magic Reverse Desire Mating (79732)
local s,id=GetID()
local SET_GROOM_RITUAL_BEAST=SET_GROOM_RITUAL_BEAST or 0xe81

function s.initial_effect(c)
	-- ① Quick-Play: Overlay 1 Lv/Rk 2+ Female Groom Ritual Beast from field/banished onto corresponding lower-Rank Xyz
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② GY Ignition: Banish self; change 1 face-down monster on field to face-up Defense
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_POSITION)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(aux.bfgcost)
	e2:SetTarget(s.postg)
	e2:SetOperation(s.posop)
	c:RegisterEffect(e2)
end

function s.targetXyzId(code)
	if code==59670 then return 59674
	elseif code==59671 then return 59675
	elseif code==59672 then return 59676
	elseif code==59673 then return 59677
	else return 59678 end
end

function s.xyzfilter(c,e,tp,mc,xcode)
	local fromField=mc:IsLocation(LOCATION_MZONE)
	return c:IsCode(xcode) and c:IsType(TYPE_XYZ) and c:IsSetCard(SET_GROOM_RITUAL_BEAST)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,false,false)
		and Duel.GetLocationCountFromEx(tp,tp,fromField and mc or nil,c)>0
end

function s.matfilter(c,e,tp)
	if not c:IsType(TYPE_MONSTER) or not c:IsSetCard(SET_GROOM_RITUAL_BEAST) or not Era.IsFemale(c) then return false end
	if c:IsLocation(LOCATION_REMOVED) and not c:IsFaceup() then return false end
	local lvrk=c:IsType(TYPE_XYZ) and c:GetRank() or c:GetLevel()
	if lvrk<2 then return false end
	local xcode=s.targetXyzId(c:GetOriginalCode())
	return Duel.IsExistingMatchingCard(s.xyzfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,c,xcode)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.IsExistingMatchingCard(s.matfilter,tp,LOCATION_MZONE+LOCATION_REMOVED,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local mg=Duel.SelectMatchingCard(tp,s.matfilter,tp,LOCATION_MZONE+LOCATION_REMOVED,0,1,1,nil,e,tp)
	local mc=mg:GetFirst()
	if not mc then return end
	local xcode=s.targetXyzId(mc:GetOriginalCode())
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local xg=Duel.SelectMatchingCard(tp,s.xyzfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,mc,xcode)
	local xc=xg:GetFirst()
	if not xc then return end
	local fromField=mc:IsLocation(LOCATION_MZONE)
	local wasXyz=mc:IsType(TYPE_XYZ)
	Era.NotifyCards(tp,mc,{mc})
	Stage.Notify("duel:59670:ride",tp,Era.OriginCode(mc),300,1,Era.OriginOwner(mc),Era.OriginCode(mc))
	if fromField then
		local og=mc:GetOverlayGroup()
		if #og>0 then
			Duel.Overlay(xc,og)
		end
	end
	xc:SetMaterial(Group.FromCards(mc))
	Duel.Overlay(xc,Group.FromCards(mc))
	if Duel.SpecialSummon(xc,SUMMON_TYPE_XYZ,tp,tp,false,false,POS_FACEUP)>0 then
		xc:CompleteProcedure()
		if fromField and not wasXyz then
			Era.AddXyzMaterial(xc,tp,1)
		end
	end
end

function s.postg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFacedown,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_POSITION,nil,1,PLAYER_ALL,LOCATION_MZONE)
end
function s.posop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
	local g=Duel.SelectMatchingCard(tp,Card.IsFacedown,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	if #g>0 then
		Duel.ChangePosition(g,POS_FACEUP_DEFENSE)
	end
end
