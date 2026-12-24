--ガガガガール.zin / GA-Gir.zin
local s,id=c39824,39824
local ERA_FLAG_ERA_CARD=ERA_FLAG_ERA_CARD or 0xe0fc
local function is_era(tc)
	return tc and (Era.IsEraCard(tc) or tc:GetFlagEffect(ERA_FLAG_ERA_CARD)>0)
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
	--① HOPT Ignition (hand): If a ".zin" card is on the field, SS this card to opp field in ATK (Touchable),
	--   then choose 1 ".zin" monster opp controls and make its ATK 0
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_ATKCHANGE)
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
	--DOT_ZIN_ACT on battle with an "E.R.A" monster
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_BATTLE_START)
	e4:SetCondition(s.actcon)
	e4:SetOperation(s.actop)
	c:RegisterEffect(e4)
end

function s.zinfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DOT_ZIN)
end
function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.zinfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)<=0 then return end
	if Duel.SpecialSummon(c,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)>0 then
		Era.GrantTouch(c)
		Era.Trigger(c,"zin_expose",c,0,c,tp)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
		local g=Duel.SelectMatchingCard(tp,s.zinfilter,tp,0,LOCATION_MZONE,1,1,nil)
		local tc=g:GetFirst()
		if tc then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_SET_ATTACK_FINAL)
			e1:SetValue(0)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			Era.Trigger(c,"zin_soften",tc,0,c,tp)
		end
	end
end

function s.indval(e,c)
	return is_era(c)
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
