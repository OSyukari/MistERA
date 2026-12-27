--マスカレーナ.zin / MasQurena.zin
local s,id=c39822,39822
local ERA_FLAG_ERA_CARD=ERA_FLAG_ERA_CARD or 0xe0fc
local function is_era(tc)
	return tc and (Era.IsEraCard(tc) or tc:GetFlagEffect(ERA_FLAG_ERA_CARD)>0)
end
local function grant_era(tc)
	if Era.GrantEra then Era.GrantEra(tc)
	elseif tc then tc:RegisterFlagEffect(ERA_FLAG_ERA_CARD,RESET_EVENT+RESETS_STANDARD,0,1) end
end
local function dot_zin_act(c,bc)
	if Era.DotZinAct then Era.DotZinAct(c,bc) return end
	if not c or not bc then return end
	local tp=c:GetControler()
	local trig,src
	if bc:IsSetCard(SET_TENTACLE) then trig,src="zin_act_tentacle",c
	elseif bc:IsSetCard(SET_SLIME) then trig,src="zin_act_slime",c
	elseif bc:IsSetCard(SET_GOBLIN) then trig,src="zin_act_goblin",c
	else
		local g=Era.Gender(bc)
		if g==ERA_GENDER_FEMALE then trig,src="zin_act_female",bc
		elseif g==ERA_GENDER_MALE then trig,src="zin_act_male",bc
		elseif g==ERA_GENDER_FUTANARI then trig,src="zin_act_futanari",bc
		else trig,src="zin_act_other",bc end
	end
	Era.NotifyCards(tp,src,{c})
	Stage.Notify("duel:39820:"..trig,tp,Era.OriginCode(src),0,1,Era.OriginOwner(c),Era.OriginCode(c))
end

function s.initial_effect(c)
	--① HOPT Ignition (hand): If you control no monsters, SS this card to opp field in ATK (Touchable),
	--   then SS 1 gendered monster from your Extra Deck (ignoring conditions) negated, "E.R.A",
	--   cannot be material, solo attack, and cannot activate its name's effects for rest of Duel
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--②a Cannot change battle position
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_CANNOT_CHANGE_POSITION)
	c:RegisterEffect(e2)
	--②b Cannot be destroyed by battle with an "E.R.A" monster
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	e3:SetValue(s.indval)
	c:RegisterEffect(e3)
	--③ While face-up, "E.R.A" cards on either field cannot be destroyed by card effects
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e4:SetRange(LOCATION_MZONE)
	e4:SetTargetRange(LOCATION_ONFIELD,LOCATION_ONFIELD)
	e4:SetTarget(s.protg)
	e4:SetValue(1)
	c:RegisterEffect(e4)
	--DOT_ZIN_ACT on battle with an "E.R.A" monster
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_BATTLE_START)
	e5:SetCondition(s.actcon)
	e5:SetOperation(s.actop)
	c:RegisterEffect(e5)
end

function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0
end
function s.exfilter(c,e,tp)
	return Era.IsGendered(c)
		and Era.GetLocationCountFromExFree(tp,tp,nil,c)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp)
			and Duel.IsExistingMatchingCard(s.exfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)<=0 then return end
	if Duel.SpecialSummon(c,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)>0 then
		Era.GrantTouch(c)
		Era.Trigger(c,"zin_expose",c,0,c,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,s.exfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
		local tc=g:GetFirst()
		if tc and Era.SpecialSummonStepFromExFree(tc,0,tp,tp,true,false,POS_FACEUP) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e2)
			--Solo attack: while face-up, other monsters you control cannot attack
			local e3=Effect.CreateEffect(c)
			e3:SetType(EFFECT_TYPE_FIELD)
			e3:SetCode(EFFECT_CANNOT_ATTACK)
			e3:SetRange(LOCATION_MZONE)
			e3:SetTargetRange(LOCATION_MZONE,0)
			e3:SetTarget(function(eff,ac) return ac~=eff:GetHandler() end)
			e3:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e3)
			Era.CannotBeMaterial(tc,c)
			grant_era(tc)
			Duel.SpecialSummonComplete()
			--Duel-long activation prohibition for that monster's name
			local code=tc:GetCode()
			local ep=Effect.CreateEffect(c)
			ep:SetType(EFFECT_TYPE_FIELD)
			ep:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
			ep:SetCode(EFFECT_CANNOT_ACTIVATE)
			ep:SetTargetRange(1,0)
			ep:SetValue(function(eff,re,rp) return re:GetHandler():IsCode(code) end)
			Duel.RegisterEffect(ep,tp)
			Era.Trigger(c,"zin_ex_summon",tc,0,c,tp)
		end
	end
end

function s.indval(e,c)
	return is_era(c)
end
function s.protg(e,tc)
	return tc:IsFaceup() and is_era(tc)
end
function s.actcon(e,tp,eg,ep,ev,re,r,rp)
	local bc=e:GetHandler():GetBattleTarget()
	return bc and is_era(bc)
end
function s.actop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	dot_zin_act(c,bc)
end
