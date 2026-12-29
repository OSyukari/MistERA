--神命顕現全姦天 (Phallicism Order - Breed Them All)
local s,id=GetID()
local SET_PHALLICISM=SET_PHALLICISM or 0xe7a
local ERA_FLAG_PHA_SLAVE=ERA_FLAG_PHA_SLAVE or 0xe0fa
function s.initial_effect(c)
	--① Leave-field replacement: place Sacred Phallus (59904) in S/T Zone instead
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetCode(EFFECT_SEND_REPLACE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTarget(s.reptg)
	e1:SetOperation(s.repop)
	c:RegisterEffect(e1)
	--② Untargetable (both-effect rule is checked by Phallicism monsters when 159904 is face-up in MZone)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetValue(aux.tgoval)
	c:RegisterEffect(e2)
	--③ Quick Effect (HOPT): place 1 opp MZone/GY monster in S/T Zone as Phallicism Slave
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e3:SetCountLimit(1,id)
	e3:SetTarget(s.sltg)
	e3:SetOperation(s.slop)
	c:RegisterEffect(e3)
	--④ End Phase: slaves receive blessing, then 2000 damage (skip the End Phase in which it just awakened from 59904)
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_DAMAGE)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(function(e) return e:GetHandler():GetFlagEffect(159904)==0 end)
	e4:SetOperation(s.epop)
	c:RegisterEffect(e4)
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsLocation(LOCATION_MZONE) and c:GetDestination()~=LOCATION_SZONE
		and not c:IsReason(REASON_RULE) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 end
	return true
end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local fg=Duel.GetMatchingGroup(function(tc) return tc:IsCode(59904) and not tc:IsForbidden() end,tp,LOCATION_EXTRA,0,nil)
	local fc=#fg>0 and fg:GetFirst() or Duel.CreateToken(tp,59904)
	if fc and Duel.MoveToField(fc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(fc)
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		fc:RegisterEffect(e1)
	end
	Duel.SendtoGrave(c,REASON_RULE)
end
function s.slfilter(c)
	return c:IsType(TYPE_MONSTER) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and not c:IsForbidden()
end
function s.sltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.slfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil) end
end
function s.slop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,s.slfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,1,nil):GetFirst()
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		tc:RegisterEffect(e1)
		tc:RegisterFlagEffect(ERA_FLAG_PHA_SLAVE,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET,0,1)
		Era.Trigger(e:GetHandler(),"enslave",tc,0,e:GetHandler(),tp)
	end
end
function s.slavefilter(c)
	return c:IsFaceup() and c:GetFlagEffect(ERA_FLAG_PHA_SLAVE)>0
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local slaves=Duel.GetMatchingGroup(s.slavefilter,tp,LOCATION_SZONE,0,nil)
	for tc in aux.Next(slaves) do
		if Era.IsMale(tc) and not Era.IsFemale(tc) then
			Era.Trigger(c,"ep_blessing_male",tc,0,c,tp)
		elseif Era.IsFemale(tc) then
			Era.Trigger(c,"ep_blessing",tc,0,c,tp)
		end
	end
	Duel.Damage(1-tp,2000,REASON_EFFECT)
	Era.Trigger(c,"ep_damage",nil,20,c,tp)
end
