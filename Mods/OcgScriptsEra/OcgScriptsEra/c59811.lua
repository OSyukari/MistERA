--スノーケーブ・ホール－クラリア (Snowcave Hole - Cularia)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,aux.FilterBoolFunction(Card.IsLinkSetCard,SET_TRAPTRIX),2,2)
	--① Your End Phase: place 1 "Trap Hole" monster from GY face-up in S&T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e1:SetCode(EVENT_PHASE+PHASE_END)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.placecon)
	e1:SetTarget(s.placetg)
	e1:SetOperation(s.placeop)
	c:RegisterEffect(e1)
	--② Either Main Phase (Quick Effect): Fusion Summon 1 "Traptrix" Fusion by banishing materials from either GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON+CATEGORY_REMOVE)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	e2:SetCountLimit(1,id+200000000)
	e2:SetCondition(s.fuscon)
	e2:SetTarget(s.fustg)
	e2:SetOperation(s.fusop)
	c:RegisterEffect(e2)
	--③ Trap immunity + own "Traptrix" +200 ATK/DEF per GY Traptrix name
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCode(EFFECT_IMMUNE_EFFECT)
	e3:SetValue(s.efilter)
	c:RegisterEffect(e3)
	local e3b=Effect.CreateEffect(c)
	e3b:SetType(EFFECT_TYPE_FIELD)
	e3b:SetCode(EFFECT_UPDATE_ATTACK)
	e3b:SetRange(LOCATION_MZONE)
	e3b:SetTargetRange(LOCATION_MZONE,0)
	e3b:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_TRAPTRIX))
	e3b:SetValue(s.atkval)
	c:RegisterEffect(e3b)
	local e3c=e3b:Clone()
	e3c:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(e3c)
	s.register_hole_effects(c)
end
function s.efilter(e,te)
	return te:IsActiveType(TYPE_TRAP)
end
function s.count_gy(tp)
	local has_nest=Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_GRAVE,0,1,nil,99820)
	local g=Duel.GetMatchingGroup(function(tc)
		return tc:IsType(TYPE_MONSTER) and (has_nest or tc:IsSetCard(SET_TRAPTRIX))
	end,tp,LOCATION_GRAVE,LOCATION_GRAVE,nil)
	return g:GetClassCount(Card.GetCode)
end
function s.atkval(e,c)
	return s.count_gy(e:GetHandlerPlayer())*200
end
function s.placecon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
end
function s.placefilter(c)
	return c:IsSetCard(SET_TRAP_HOLE) and c:IsType(TYPE_MONSTER) and not c:IsForbidden()
end
function s.placetg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.placefilter,tp,LOCATION_GRAVE,0,1,nil) end
end
function s.placeop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,s.placefilter,tp,LOCATION_GRAVE,0,1,1,nil)
	local tc=g:GetFirst()
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_TRAP+TYPE_CONTINUOUS)
		tc:RegisterEffect(e1)
	end
end
function s.fuscon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph==PHASE_MAIN1 or ph==PHASE_MAIN2
end
function s.mfilter(c)
	return c:IsType(TYPE_MONSTER) and c:IsCanBeFusionMaterial() and c:IsAbleToRemove()
end
function s.fustgfilter(c,e,tp,m,chkf)
	return c:IsType(TYPE_FUSION) and c:IsSetCard(SET_TRAPTRIX)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false)
		and c:CheckFusionMaterial(m,nil,chkf)
end
function s.fustg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local chkf=tp
		local mg=Duel.GetMatchingGroup(s.mfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,nil)
		return Duel.IsExistingMatchingCard(s.fustgfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,mg,chkf)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,4,PLAYER_ALL,LOCATION_GRAVE)
end
function s.fusop(e,tp,eg,ep,ev,re,r,rp)
	local chkf=tp
	local mg=Duel.GetMatchingGroup(s.mfilter,tp,LOCATION_GRAVE,LOCATION_GRAVE,nil)
	local sg=Duel.GetMatchingGroup(s.fustgfilter,tp,LOCATION_EXTRA,0,nil,e,tp,mg,chkf)
	if #sg==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=sg:Select(tp,1,1,nil):GetFirst()
	if not tc then return end
	local mat=Duel.SelectFusionMaterial(tp,tc,mg,nil,chkf)
	if #mat==0 then return end
	tc:SetMaterial(mat)
	Duel.Remove(mat,POS_FACEUP,REASON_EFFECT+REASON_MATERIAL+REASON_FUSION)
	Duel.BreakEffect()
	if Duel.SpecialSummon(tc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then
		tc:CompleteProcedure()
	end
end
function s.raf_filter(tc,tp)
	return tc:IsSummonPlayer(1-tp) and tc:IsLocation(LOCATION_MZONE)
end
function s.register_hole_effects(c)
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(id,3))
	e4:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_DISABLE)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e4:SetCode(EVENT_ATTACK_ANNOUNCE)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCondition(function(e,tp)
		local hc=e:GetHandler()
		local at=Duel.GetAttacker()
		return hc:IsFaceup() and at and at:IsControler(1-tp)
			and Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_GRAVE,0,1,nil,59813)
	end)
	e4:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return e:GetHandler():IsAbleToGraveAsCost() end
		Duel.SendtoGrave(e:GetHandler(),REASON_COST)
	end)
	e4:SetOperation(function(e,tp)
		local at=Duel.GetAttacker()
		if at and at:IsRelateToBattle() and at:IsFaceup() then
			local hc=e:GetHandler()
			local ea=Effect.CreateEffect(hc)
			ea:SetType(EFFECT_TYPE_SINGLE)
			ea:SetCode(EFFECT_SET_ATTACK_FINAL)
			ea:SetValue(0)
			ea:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ea)
			local ep=Effect.CreateEffect(hc)
			ep:SetType(EFFECT_TYPE_SINGLE)
			ep:SetCode(EFFECT_CANNOT_CHANGE_POSITION)
			ep:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ep)
			local ed=Effect.CreateEffect(hc)
			ed:SetType(EFFECT_TYPE_SINGLE)
			ed:SetCode(EFFECT_DISABLE)
			ed:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ed)
			local ed2=Effect.CreateEffect(hc)
			ed2:SetType(EFFECT_TYPE_SINGLE)
			ed2:SetCode(EFFECT_DISABLE_EFFECT)
			ed2:SetReset(RESET_EVENT+RESETS_STANDARD)
			at:RegisterEffect(ed2)
		end
	end)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetDescription(aux.Stringid(id,4))
	e5:SetCategory(CATEGORY_DESTROY)
	e5:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e5:SetProperty(EFFECT_FLAG_DELAY)
	e5:SetCode(EVENT_SUMMON_SUCCESS)
	e5:SetRange(LOCATION_SZONE)
	e5:SetCondition(function(e,tp,eg)
		return e:GetHandler():IsFaceup() and eg:IsExists(s.raf_filter,1,nil,tp)
			and Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_GRAVE,0,1,nil,59812)
	end)
	e5:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		local g=eg:Filter(s.raf_filter,nil,tp)
		if chk==0 then return #g>0 end
		g:AddCard(e:GetHandler())
		Duel.SetTargetCard(eg)
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,#g,0,0)
	end)
	e5:SetOperation(function(e,tp,eg)
		local hc=e:GetHandler()
		if not hc:IsRelateToEffect(e) then return end
		local g=eg:Filter(function(tc) return s.raf_filter(tc,tp) and tc:IsRelateToEffect(e) end,nil)
		for tc in aux.Next(g) do
			if Era.IsFemale(tc) then Era.Trigger(hc,"predation",tc,0,hc,tp) end
		end
		g:AddCard(hc)
		Duel.Destroy(g,REASON_EFFECT)
	end)
	c:RegisterEffect(e5)
	local e5b=e5:Clone()
	e5b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e5b)
	local e6=Effect.CreateEffect(c)
	e6:SetDescription(aux.Stringid(id,5))
	e6:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e6:SetCode(EVENT_PHASE+PHASE_END)
	e6:SetRange(LOCATION_SZONE)
	e6:SetCountLimit(1)
	e6:SetCondition(function(e,tp)
		return e:GetHandler():IsFaceup() and Duel.GetTurnPlayer()==tp
	end)
	e6:SetOperation(function(e,tp)
		local hc=e:GetHandler()
		if not hc:IsRelateToEffect(e) or not hc:IsFaceup() then return end
		Era.Trigger(hc,"hole_milk",nil,0,hc,tp)
		local honey=Duel.CreateToken(tp,99823)
		Duel.SendtoGrave(honey,REASON_EFFECT)
	end)
	c:RegisterEffect(e6)
end
