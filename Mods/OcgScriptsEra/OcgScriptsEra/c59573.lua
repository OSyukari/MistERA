--59573 ハゥニィトリック・マリー (Hornytrick Mary)
local s,id=GetID()
local SET_GHOSTRICK=SET_GHOSTRICK or 0x8d
function s.initial_effect(c)
	c:EnableReviveLimit()
	--Standard Link-1: 1 non-Link Ghostrick monster
	aux.AddLinkProcedure(c,s.matfilter,1,1)
	--Alt Link-1 (OPT): send 1 face-down Defense Position monster from either field to GY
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
	e0:SetValue(SUMMON_TYPE_LINK)
	c:RegisterEffect(e0)
	--① Main Phase: SS 1 non-Link Ghostrick monster from Deck/ED with Level/Rank <= Set cards on field (+1 Xyz mat if Xyz)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Opponent attack declaration while you control a face-down Defense Position monster (Master Rule adaptation for Link): negate attack
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,2))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.negcon)
	e2:SetOperation(s.negop)
	c:RegisterEffect(e2)
	--③ End Phase reaction: dream exposure prank on opponent's face-down Defense Position gendered monsters (works face-up or face-down)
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
function s.matfilter(c)
	return c:IsLinkSetCard(SET_GHOSTRICK) and not c:IsLinkType(TYPE_LINK)
end
function s.altfilter(c,tp,sc)
	return c:IsPosition(POS_FACEDOWN_DEFENSE) and c:IsAbleToGraveAsCost()
		and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function s.altcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.IsExistingMatchingCard(s.altfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,tp,c)
end
function s.alttg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local g=Duel.GetMatchingGroup(s.altfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil,tp,c)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_LMATERIAL)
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
	local mg=Group.FromCards(tc)
	c:SetMaterial(mg)
	Duel.SendtoGrave(mg,REASON_MATERIAL+REASON_LINK)
end
function s.spfilter(c,e,tp,maxlv)
	if not c:IsSetCard(SET_GHOSTRICK) or c:IsType(TYPE_LINK) then return false end
	local val=c:IsType(TYPE_XYZ) and c:GetRank() or c:GetLevel()
	if val<=0 or val>maxlv then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
	end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local ct=Duel.GetMatchingGroupCount(Card.IsFacedown,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
		return ct>0 and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,nil,e,tp,ct)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_DECK+LOCATION_EXTRA)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local ct=Duel.GetMatchingGroupCount(Card.IsFacedown,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
	if ct<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_DECK+LOCATION_EXTRA,0,1,1,nil,e,tp,ct):GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 and tc:IsType(TYPE_XYZ) then
		Era.AddXyzMaterial(tc,tp,1)
	end
end
function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return Duel.GetAttacker():IsControler(1-tp)
		and (c:IsPosition(POS_FACEDOWN_DEFENSE)
			or Duel.IsExistingMatchingCard(Card.IsPosition,tp,LOCATION_MZONE,0,1,nil,POS_FACEDOWN_DEFENSE))
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	Duel.NegateAttack()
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
					Era.Trigger(mc,"prank",tc,0,mc,p)
				end
			end
		end
	end
end
