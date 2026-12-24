--59574 ハゥニィトリック・ゆきにゃんこ (Hornytrick Yuki-Nekomusume)
local s,id=GetID()
local SET_GHOSTRICK=SET_GHOSTRICK or 0x8d
function s.initial_effect(c)
	c:EnableReviveLimit()
	--Standard Xyz: 2 Level 2 Ghostrick monsters
	aux.AddXyzProcedure(c,aux.FilterBoolFunction(Card.IsSetCard,SET_GHOSTRICK),2,2)
	--Alt Xyz (OPT): overlay 1 face-down Defense Position Ghostrick monster you control
	local e0=Effect.CreateEffect(c)
	e0:SetDescription(aux.Stringid(id,0))
	e0:SetType(EFFECT_TYPE_FIELD)
	e0:SetCode(EFFECT_SPSUMMON_PROC)
	e0:SetProperty(EFFECT_FLAG_UNCOPYABLE)
	e0:SetRange(LOCATION_EXTRA)
	e0:SetCountLimit(1,id+200000,EFFECT_COUNT_CODE_OATH)
	e0:SetCondition(s.altcon)
	e0:SetTarget(s.alttg)
	e0:SetOperation(s.altop)
	e0:SetValue(SUMMON_TYPE_XYZ)
	c:RegisterEffect(e0)
	--① Quick Effect (Soft OPT): Detach 1; flip 2 face-up monsters face-down Defense Position (cannot change battle position)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1)
	e1:SetCost(s.poscost)
	e1:SetTarget(s.postg)
	e1:SetOperation(s.posop)
	c:RegisterEffect(e1)
	--② Sent to GY: SS 1 other Ghostrick monster from GY face-down Defense Position (ignoring Summoning conditions)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,2))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_TO_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--②b Becomes Xyz Material: grant one-shot EVENT_SPSUMMON_SUCCESS trigger to the Xyz Monster (attached cards cannot start chains in ygopro-core)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e2b:SetCode(EVENT_BE_MATERIAL)
	e2b:SetCondition(s.matcon)
	e2b:SetOperation(s.matop)
	c:RegisterEffect(e2b)
	--③ End Phase reaction: dream prank on opponent's face-down Defense Position gendered monsters (works face-up or face-down)
	if not s.global_check then
		s.global_check=true
		local ge=Effect.CreateEffect(c)
		ge:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		ge:SetCode(EVENT_PHASE+PHASE_END)
		ge:SetCountLimit(1)
		ge:SetOperation(s.reactop)
		Duel.RegisterEffect(ge,0)
	end
end
function s.altfilter(c,tp,sc)
	return c:IsPosition(POS_FACEDOWN_DEFENSE) and c:IsSetCard(SET_GHOSTRICK)
		and c:IsCanBeXyzMaterial(sc) and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function s.altcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.IsExistingMatchingCard(s.altfilter,tp,LOCATION_MZONE,0,1,nil,tp,c)
end
function s.alttg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local g=Duel.GetMatchingGroup(s.altfilter,tp,LOCATION_MZONE,0,nil,tp,c)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_XMATERIAL)
	local tc=g:SelectUnselect(nil,tp,false,true,1,1)
	if tc then
		e:SetLabelObject(tc)
		return true
	end
	return false
end
function s.altop(e,tp,eg,ep,ev,re,r,rp,c)
	local tc=e:GetLabelObject()
	if not tc then return end
	local og=tc:GetOverlayGroup()
	if #og>0 then Duel.Overlay(c,og) end
	local mg=Group.FromCards(tc)
	c:SetMaterial(mg)
	Duel.Overlay(c,mg)
end
function s.poscost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.posfilter(c)
	return c:IsFaceup() and c:IsCanTurnSet()
end
function s.postg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.posfilter,tp,LOCATION_MZONE,LOCATION_MZONE,2,nil) end
	Duel.SetOperationInfo(0,CATEGORY_POSITION,nil,2,PLAYER_ALL,LOCATION_MZONE)
end
function s.posop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
	local g=Duel.SelectMatchingCard(tp,s.posfilter,tp,LOCATION_MZONE,LOCATION_MZONE,2,2,nil)
	if #g>0 and Duel.ChangePosition(g,POS_FACEDOWN_DEFENSE)>0 then
		for tc in aux.Next(g) do
			if tc:IsPosition(POS_FACEDOWN_DEFENSE) then
				local e1=Effect.CreateEffect(e:GetHandler())
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetCode(EFFECT_CANNOT_CHANGE_POSITION)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD)
				tc:RegisterEffect(e1)
			end
		end
	end
end
function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_GHOSTRICK) and not c:IsCode(id)
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEDOWN_DEFENSE)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 and Duel.SpecialSummon(g,0,tp,tp,true,false,POS_FACEDOWN_DEFENSE)>0 then
		Duel.ConfirmCards(1-tp,g)
	end
end
function s.matcon(e,tp,eg,ep,ev,re,r,rp)
	return r&REASON_XYZ~=0
end
function s.matop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local xyz=c:GetReasonCard()
	if not xyz then return end
	local ge=Effect.CreateEffect(c)
	ge:SetDescription(aux.Stringid(id,2))
	ge:SetCategory(CATEGORY_SPECIAL_SUMMON)
	ge:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	ge:SetProperty(EFFECT_FLAG_DELAY)
	ge:SetCode(EVENT_SPSUMMON_SUCCESS)
	ge:SetCountLimit(1,id)
	ge:SetCondition(function(te) return te:GetHandler():IsSummonType(SUMMON_TYPE_XYZ) end)
	ge:SetTarget(s.sptg)
	ge:SetOperation(s.spop)
	ge:SetReset(RESET_EVENT+RESETS_STANDARD)
	xyz:RegisterEffect(ge,true)
end
function s.reactfilter(c)
	return c:IsPosition(POS_FACEDOWN_DEFENSE) and Era.IsGendered(c)
end
function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	for p=0,1 do
		local mine=Duel.GetMatchingGroup(function(mc) return mc:GetOriginalCode()==id end,p,LOCATION_MZONE,0,nil)
		if #mine>0 then
			local targets=Duel.GetMatchingGroup(s.reactfilter,p,0,LOCATION_MZONE,nil)
			for mc in aux.Next(mine) do
				for tc in aux.Next(targets) do
					if Era.Gender(tc)==ERA_GENDER_FEMALE then
						Era.Trigger(mc,"prank_f",tc,0,mc,p)
					else
						Era.Trigger(mc,"prank_m",tc,0,mc,p)
					end
				end
			end
		end
	end
end
