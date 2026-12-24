-- Solfachord Idol Live Gate (79860)
-- JP 79860_ドレミアイドル・交響舞台.ERB
local s,id=GetID()
local SET_DOREMI_IDOL=SET_DOREMI_IDOL or 0xe78
local SET_SOLFACHORD=SET_SOLFACHORD or 0x162
local TOKEN_AUDIENCE=179860

function s.initial_effect(c)
	-- ① Activate (HOPT): if opp controls no monsters, SS 1 "First Audience" Token to opp field in Defense Position
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOKEN)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② When your "Solfachord Idol" monster battles an opp monster: negate attack, make opp monster a Fan, and if it wasn't already a Fan, place your idol in PZone/SZone
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetRange(LOCATION_FZONE)
	e2:SetCondition(s.atkcon)
	e2:SetOperation(s.atkop)
	c:RegisterEffect(e2)
	-- ③ Opponent's turn, when you SS a "Solfachord" EX monster: make all face-up opp monsters Fans of that monster
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_SPSUMMON_SUCCESS)
	e3:SetRange(LOCATION_FZONE)
	e3:SetCondition(s.livecon)
	e3:SetOperation(s.liveop)
	c:RegisterEffect(e3)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	if Duel.GetFieldGroupCount(tp,0,LOCATION_MZONE)==0
		and Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,TOKEN_AUDIENCE,SET_DOREMI_IDOL,TYPES_TOKEN_MONSTER,0,0,1,RACE_FAIRY,ATTRIBUTE_EARTH,POS_FACEUP_DEFENSE,1-tp) then
		local token=Duel.CreateToken(tp,TOKEN_AUDIENCE)
		Duel.SpecialSummon(token,0,tp,1-tp,false,false,POS_FACEUP_DEFENSE)
	end
end

function s.getbattle(tp)
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	if not a or not d then return nil,nil end
	if a:IsControler(tp) then return a,d end
	if d:IsControler(tp) then return d,a end
	return nil,nil
end
function s.canplace(c,tp)
	if c:IsType(TYPE_PENDULUM) and (Duel.CheckLocation(tp,LOCATION_PZONE,0) or Duel.CheckLocation(tp,LOCATION_PZONE,1)) then
		return true
	end
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
end
function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	local myMon,oppMon=s.getbattle(tp)
	if not myMon or not oppMon then return false end
	if not (myMon:IsFaceup() and myMon:IsSetCard(SET_DOREMI_IDOL) and oppMon:IsFaceup()) then return false end
	if not Era.Doremi.IsAnyFan(oppMon) and not s.canplace(myMon,tp) then return false end
	return true
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local myMon,oppMon=s.getbattle(tp)
	if not myMon or not oppMon or not myMon:IsFaceup() or not oppMon:IsFaceup() then return end
	local wasFan=Era.Doremi.IsAnyFan(oppMon)
	Era.Doremi.AddFan(myMon,tp,oppMon,myMon:GetOriginalCode())
	Duel.NegateAttack()
	if not wasFan and myMon:IsLocation(LOCATION_MZONE) and myMon:IsControler(tp) then
		if myMon:IsType(TYPE_PENDULUM) and (Duel.CheckLocation(tp,LOCATION_PZONE,0) or Duel.CheckLocation(tp,LOCATION_PZONE,1)) then
			Duel.MoveToField(myMon,tp,tp,LOCATION_PZONE,POS_FACEUP,true)
		elseif Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
			if Duel.MoveToField(myMon,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
				local e1=Effect.CreateEffect(e:GetHandler())
				e1:SetCode(EFFECT_CHANGE_TYPE)
				e1:SetType(EFFECT_TYPE_SINGLE)
				e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
				e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
				e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
				myMon:RegisterEffect(e1)
			end
		end
	end
end

function s.exfilter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsSetCard(SET_SOLFACHORD)
		and c:IsType(TYPE_FUSION+TYPE_SYNCHRO+TYPE_XYZ+TYPE_LINK)
end
function s.livecon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp and eg:IsExists(s.exfilter,1,nil,tp)
		and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil)
end
function s.liveop(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	local idol=eg:Filter(s.exfilter,nil,tp):GetFirst()
	if not idol then return end
	local idolCode=idol:GetOriginalCode()
	local g=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		Era.Doremi.AddFan(idol,tp,tc,idolCode)
	end
end
