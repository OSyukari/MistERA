-- Lewd Abyss Script - Heroine in Pinch!? (79807)
local s,id=GetID()
local SET_ERA_ABYSSACTOR=SET_ERA_ABYSSACTOR or 0xe70
function s.initial_effect(c)
	-- ① When a Female monster is destroyed by battle: SS 1 from either GY/face-up EX, inflict damage equal to its original ATK
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_DAMAGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_BATTLE_DESTROYED)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.tg1)
	e1:SetOperation(s.op1)
	c:RegisterEffect(e1)
	-- ② Destroyed by opponent's card effect while an EraAbyssActor card is on either field: steal 1 from opp hand (SS if Female, else add to hand)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_DESTROYED)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.con2)
	e2:SetTarget(s.tg2)
	e2:SetOperation(s.op2)
	c:RegisterEffect(e2)
end
function s.generateFilm(tp,actress)
	if not actress then return end
	if not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79805) end,tp,LOCATION_FZONE,0,1,nil) then return end
	if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 then return end
	local film=Duel.CreateToken(1-tp,179805)
	if Duel.MoveToField(film,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
		local code=actress:GetCode()
		film:RegisterFlagEffect(179805,RESET_EVENT+RESETS_STANDARD,0,1,code)
		Duel.Hint(HINT_CODE,tp,code)
	end
end
function s.bdfilter(c,e,tp)
	if not (c:IsType(TYPE_MONSTER) and Era.IsFemale(c)) then return false end
	if not (c:IsLocation(LOCATION_GRAVE) or (c:IsLocation(LOCATION_EXTRA) and c:IsFaceup())) then return false end
	if not c:IsCanBeSpecialSummoned(e,0,tp,false,false) then return false end
	if c:IsLocation(LOCATION_EXTRA) then
		return Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
	end
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
end
function s.tg1(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return eg:IsExists(s.bdfilter,1,nil,e,tp) end
	local g=eg:Filter(s.bdfilter,nil,e,tp)
	Duel.SetTargetCard(g)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,0)
end
function s.op1(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetChainInfo(0,CHAININFO_TARGET_CARDS):Filter(function(tc)
		return tc:IsRelateToEffect(e) and s.bdfilter(tc,e,tp)
	end,nil)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.Trigger(e:GetHandler(),"pinch",tc,500,tc,tp)
		s.generateFilm(tp,tc)
		local atk=math.max(0,tc:GetBaseAttack())
		if atk>0 then
			Duel.Damage(1-tp,atk,REASON_EFFECT)
		end
	end
end
function s.actorfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_ERA_ABYSSACTOR)
end
function s.con2(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:IsReason(REASON_EFFECT) and rp==1-tp
		and Duel.IsExistingMatchingCard(s.actorfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
end
function s.tg2(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0 end
end
function s.op2(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
	if #g==0 then return end
	Duel.ConfirmCards(tp,g)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local tc=g:Select(tp,1,1,nil):GetFirst()
	if not tc then
		Duel.ShuffleHand(1-tp)
		return
	end
	if tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc)
		and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and tc:IsCanBeSpecialSummoned(e,0,tp,false,false) then
		if Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
			Era.Trigger(e:GetHandler(),"pinch_destroy",tc,500,tc,tp)
			s.generateFilm(tp,tc)
		end
	else
		Duel.SendtoHand(tc,tp,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,tc)
	end
	Duel.ShuffleHand(1-tp)
end
