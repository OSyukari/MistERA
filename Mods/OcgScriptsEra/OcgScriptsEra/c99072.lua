--淫塗の蜜穴 / Lewd-Coated Honey Hole
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
local ERA_FLAG_WAKURANMA_PRISONER=ERA_FLAG_WAKURANMA_PRISONER or 0xe0fd
function s.initial_effect(c)
	c:SetUniqueOnField(1,0,id)
	--Storage effect for captured monster
	local es=Effect.CreateEffect(c)
	es:SetType(EFFECT_TYPE_SINGLE)
	es:SetCode(id)
	c:RegisterEffect(es)
	--① Capture opponent face-up monster & remain face-up
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_REMOVE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCondition(s.capcon)
	e1:SetCost(s.capcost)
	e1:SetTarget(s.captg)
	e1:SetOperation(s.capop)
	e1:SetLabelObject(es)
	c:RegisterEffect(e1)
	--② Release effect is registered dynamically in s.capop after EFFECT_CHANGE_TYPE(TYPE_TRAP+TYPE_CONTINUOUS)
	--③ Self-destruct if no Wakuranma in GY or no captured monster while face-up
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCode(EFFECT_SELF_DESTROY)
	e3:SetCondition(s.sdcon)
	e3:SetLabelObject(es)
	c:RegisterEffect(e3)
	--④ End Phase reaction for captured monster
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(s.epcon)
	e4:SetOperation(s.epop)
	e4:SetLabelObject(es)
	c:RegisterEffect(e4)
end
function s.gywak(c)
	return c:IsSetCard(SET_WAKURANMA) and c:IsType(TYPE_MONSTER)
end
function s.capcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.gywak,tp,LOCATION_GRAVE,0,1,nil)
end
function s.capcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local c=e:GetHandler()
	local cid=Duel.GetChainInfo(0,CHAININFO_CHAIN_ID)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_REMAIN_FIELD)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_CHAIN_DISABLED)
	e2:SetOperation(function(_,_,_,_,ev_ev)
		if Duel.GetChainInfo(ev_ev,CHAININFO_CHAIN_ID)==cid then
			c:CancelToGrave(false)
		end
	end)
	e2:SetReset(RESET_CHAIN)
	Duel.RegisterEffect(e2,tp)
end
function s.captg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and chkc:IsFaceup() and chkc:IsAbleToRemove() end
	if chk==0 then return Duel.IsExistingTarget(function(tc) return tc:IsFaceup() and tc:IsAbleToRemove() end,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectTarget(tp,function(tc) return tc:IsFaceup() and tc:IsAbleToRemove() end,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,g,1,0,0)
end
function s.capop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not c:IsRelateToEffect(e) or not tc or not tc:IsRelateToEffect(e) then
		c:CancelToGrave(false)
		return
	end
	if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_REMOVED) then
		c:CancelToGrave(true)
		local et=Effect.CreateEffect(c)
		et:SetType(EFFECT_TYPE_SINGLE)
		et:SetCode(EFFECT_CHANGE_TYPE)
		et:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		et:SetValue(TYPE_TRAP+TYPE_CONTINUOUS)
		et:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(et)
		local es=e:GetLabelObject()
		es:SetLabelObject(tc)
		c:RegisterFlagEffect(ERA_FLAG_WAKURANMA_PRISONER,RESET_EVENT+RESETS_STANDARD,EFFECT_FLAG_CANNOT_DISABLE,1)
		local er=Effect.CreateEffect(c)
		er:SetDescription(aux.Stringid(id,1))
		er:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOGRAVE)
		er:SetType(EFFECT_TYPE_QUICK_O)
		er:SetCode(EVENT_FREE_CHAIN)
		er:SetRange(LOCATION_SZONE)
		er:SetCountLimit(1,id+100)
		er:SetHintTiming(TIMING_MAIN_END+TIMING_END_PHASE,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END+TIMING_END_PHASE)
		er:SetCondition(s.relcon)
		er:SetTarget(s.reltg)
		er:SetOperation(s.relop)
		er:SetLabelObject(es)
		er:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(er)
		local er2=er:Clone()
		er2:SetType(EFFECT_TYPE_IGNITION)
		er2:SetLabelObject(es)
		c:RegisterEffect(er2)
		local g=Era.Gender(tc)
		if Era.IsGendered(tc) then
			local gcode=(g==ERA_GENDER_FEMALE) and 1 or (g==ERA_GENDER_FUTANARI) and 3 or 2
			Era.Trigger(c,"capture",tc,gcode,c,tp)
		end
	else
		c:CancelToGrave(false)
	end
end
function s.getPrisoner(c,es)
	if c:GetFlagEffect(ERA_FLAG_WAKURANMA_PRISONER)==0 then return nil end
	local tc=es:GetLabelObject()
	if tc and tc:IsLocation(LOCATION_REMOVED) then return tc end
	return nil
end
function s.relcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsFaceup() and s.getPrisoner(c,e:GetLabelObject())~=nil
		and Duel.IsExistingMatchingCard(s.gywak,tp,LOCATION_GRAVE,0,1,nil)
end
function s.reltg(e,tp,eg,ep,ev,re,r,rp,chk)
	local tc=s.getPrisoner(e:GetHandler(),e:GetLabelObject())
	if chk==0 then
		if not tc then return false end
		local b1=Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,tp)
		local b2=Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp)
		return b1 or b2
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,tc,1,0,0)
end
function s.relop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local es=e:GetLabelObject()
	local tc=s.getPrisoner(c,es)
	if not c:IsRelateToEffect(e) or not tc then return end
	local b1=Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,tp)
	local b2=Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp)
	if not b1 and not b2 then return end
	local dest=tp
	if b1 and b2 then
		local op=Duel.SelectOption(tp,aux.Stringid(id,2),aux.Stringid(id,3))
		dest=(op==0) and tp or (1-tp)
	elseif b2 then
		dest=1-tp
	end
	if Duel.SpecialSummon(tc,0,tp,dest,false,false,POS_FACEUP)>0 then
		es:SetLabelObject(nil)
		c:ResetFlagEffect(ERA_FLAG_WAKURANMA_PRISONER)
		local gyg=Duel.GetMatchingGroup(s.gywak,tp,LOCATION_GRAVE,0,nil)
		for wc in aux.Next(gyg) do
			Era.Wakuranma.AddFromCard(tc,wc)
		end
		if Era.Gender(tc)==ERA_GENDER_FEMALE then
			Era.Trigger(c,"release_f",tc,0,c,tp)
		elseif Era.HasPenis(tc) then
			Era.Trigger(c,"release_m",tc,0,c,tp)
		end
		if Era.Wakuranma.Count(tc)>=4 and c:IsCanTurnSet() and Duel.SelectYesNo(tp,aux.Stringid(id,4)) then
			Duel.ChangePosition(c,POS_FACEDOWN)
			Duel.RaiseEvent(c,EVENT_SSET,e,REASON_EFFECT,tp,tp,0)
			if Era.IsGendered(tc) then Era.Trigger(c,"rehide",tc,0,c,tp) end
		else
			Duel.SendtoGrave(c,REASON_EFFECT)
		end
	end
end
function s.sdcon(e)
	local c=e:GetHandler()
	if not c:IsFaceup() or c:IsStatus(STATUS_CHAINING) or Duel.GetCurrentChain()>0 then return false end
	return s.getPrisoner(c,e:GetLabelObject())==nil
		or not Duel.IsExistingMatchingCard(s.gywak,c:GetControler(),LOCATION_GRAVE,0,1,nil)
end
function s.epcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsFaceup() and s.getPrisoner(e:GetHandler(),e:GetLabelObject())~=nil
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=s.getPrisoner(c,e:GetLabelObject())
	if not tc then return end
	if Era.Gender(tc)==ERA_GENDER_FEMALE then
		Era.Trigger(c,"ep_play_f",tc,0,c,tp)
	elseif Era.HasPenis(tc) then
		Era.Trigger(c,"ep_play_m",tc,0,c,tp)
	end
end
