--ブラマジガール.zin / BlaMaG.zin
local s,id=c39820,39820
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
	--① HOPT Ignition (hand): Discard 1 other card, target 1 opp monster; make it "E.R.A" & take control,
	--   SS this card to opp field in ATK (Touchable), then optionally add 1 ".zin" card from GY to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_CONTROL+CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.spcost)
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
	--③ Opponent's "E.R.A" monsters gain 300 ATK per card in controller's GY
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_UPDATE_ATTACK)
	e4:SetRange(LOCATION_MZONE)
	e4:SetTargetRange(0,LOCATION_MZONE)
	e4:SetTarget(s.atktg)
	e4:SetValue(s.atkval)
	c:RegisterEffect(e4)
	--DOT_ZIN_ACT on battle with an "E.R.A" monster
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_BATTLE_START)
	e5:SetCondition(s.actcon)
	e5:SetOperation(s.actop)
	c:RegisterEffect(e5)
end

function s.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,c) end
	Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD,c)
end
function s.thfilter(c)
	return c:IsSetCard(SET_DOT_ZIN) and c:IsAbleToHand()
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and chkc:IsControlerCanBeChanged() end
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.IsExistingTarget(Card.IsControlerCanBeChanged,tp,0,LOCATION_MZONE,1,nil)
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectTarget(tp,Card.IsControlerCanBeChanged,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,g,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.GetControl(tc,tp) then
		grant_era(tc)
		Era.Trigger(c,"zin_steal",tc,0,tc,tp)
	end
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)>0
		and Duel.SpecialSummon(c,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)>0 then
		Era.GrantTouch(c)
		Era.Trigger(c,"zin_expose",c,0,c,tp)
		if Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_GRAVE,0,1,nil)
			and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_GRAVE,0,1,1,nil)
			if #sg>0 then
				Duel.SendtoHand(sg,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,sg)
			end
		end
	end
end

function s.indval(e,c)
	return is_era(c)
end
function s.atktg(e,tc)
	return is_era(tc)
end
function s.atkval(e,tc)
	return Duel.GetFieldGroupCount(e:GetHandlerPlayer(),LOCATION_GRAVE,0)*300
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
